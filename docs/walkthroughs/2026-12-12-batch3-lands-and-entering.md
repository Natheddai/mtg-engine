# Walkthrough — Card batch 3: lands and entering (+ the batch 2 checker findings)

Status: **design only, no code.** For review before the build. Engine 0.3.37 / schema v0.26 / `PlayerApi` 1.1.1 →
proposed 0.3.38 / v0.27 / 1.2.0. Mandate: `rulings/ENGINE-2026-12-12-72e517c-batch3.md` (this PR's first commit, verbatim
from mtg-reviewer `main` `2be122f`), which carries J1/J2 of `ENGINE-2026-12-11-b8ce794-review.md` and K3/K4 of
`COMPILER-2026-12-11-49d2391-review.md`. Read for this slice: the whole of `docs/INVARIANTS.md`, D41, D42, D56, D67 (reserved
ID, no entry yet), D69, D70, O-15..O-18, O-26.

**In plain terms:** I wrote each of the 16 deck cards as card data and ran the engine's own card checker on it. None of
the 16 passes whole today, and every refusal names a missing general piece rather than a broken one, with one exception:
Dwalin's hybrid cost `{1}{R/W}` makes the checker crash on load instead of naming hybrid as unsupported (finding F1). The
pieces fall into four groups: how a permanent enters (one new "choose as it enters" decision covers revealing a land,
entering as a copy and choosing a creature type or colour, plus "creatures your opponents control enter tapped" and
"unless you have two or more opponents"); mana with strings attached (spend-only, a rider, "could produce", fixed
combinations); hybrid mana in every cost; and cards with two faces that transform, with the Path of Mettle pieces
(damage to each creature lacking four keywords, "attack with at least two creatures that have …", a creature chosen at
random among those that attacked this turn). Lorehold Archivist waits for batch 5 as the ruling says, so the target is
15 of 16. The batch also fixes the checker gaps the batch 2 reviews found; the cause of Sejiri Merfolk and Summit Apes
failing is found (§7.1). Nothing here needs a Magic decision from the user; §10 lists questions for the reviewer.

## 1. Probe: what the 0.3.37 checker says today

Method: the contract has no compiled shape for any of the 16 (the compiler's deck report at `87975a7` lists every one as
residue sentences), so I wrote one card file per card in v0.26 following the manifest, and where the vocabulary has no key
I used the nearest proposed key to reach the next failure. Run through `check-card` at `72e517c`. Files are scratch, not
committed; the build commits them as test cards (§9).

| Card | 0.3.37 verdict (cause: reason) | Needs (§) |
|---|---|---|
| Spectator Seating, Spire Garden | Unimplemented: `unless` condition `opponents` (defined, `supported: false`) | §2.2 |
| Furycalm Snarl, Game Trail | Unimplemented: `unless` condition for the reveal (no key exists; O-15 names C2 `optionalCost`) | §2.3 |
| Authority of the Consuls | Unimplemented: `replaces entersBattlefield` scope `other` (self only); the life watcher is fine | §2.4 |
| Masterwork of Ingenuity | Unimplemented: instead `enterAsCopy` does not pair with `replaces entersBattlefield`; written as the Clone spell shape: Constraint `spellBodyNotOnArtifact` | §2.5 |
| Urza's Incubator | Vocabulary: subtypes value `$chosen`; the same cost modifier with a fixed `Dwarf` **passes** | §2.6 |
| Fíli and Kíli, Joyous | Structure: unknown field `spendOnly` on `addMana` | §3.1 |
| Carnelian Orb of Dragonkind | Structure: unknown field `rider` on `addMana` | §3.1 |
| Exotic Orchard | Vocabulary: no effect for "could produce" | §3.2 |
| Rugged Prairie | Structure: unknown field `combinations` on `addMana` (the hybrid cost is not reached) | §3.3, §3.4 |
| Dwalin, Weaponmaster | **fail** (exit 1): `load: bad manaCost: Unknown mana symbol {R/W}`; with `{1}{R}` it **passes** | §3.4, F1 |
| Sunbillow Verge | Position: selector field `anySubtypes` not legal at `conditionObject` (activateIf) | §3.5 |
| Temple of the False God | Unimplemented: `controls` at activateIf takes a definition selector and atLeast 1 only | §3.5 |
| Path of Mettle // Metzali | Vocabulary: layout (my file said Scryfall's `transform`; the engine's value `dfc` is in `layoutsDefinedNotImplemented`). Piece by piece: selector field `notKeywords` unknown; `damage` to `eachCreature` in a trigger not an implemented shape; effect node `transform` unknown; trigger field `atLeast` unknown; `destroy` not legal in an activated ability; Metzali's `{1}{R}, {T}: 2 damage to each opponent` **passes** | §4, §5 |
| Lorehold Archivist // Restore Relic | not probed: waits for batch 5 (O-27 graveyard counts, token copy of a card in exile, preparation 723) | batch 5 |

**F1 (finding, I15's spirit):** an unknown mana symbol in a card's `manaCost` throws in `ManaCost.Parse` and the checker
reports a load failure (exit 1), so a card the engine merely does not support reads as broken. The manifest's
`manaPattern` already keeps hybrid out of compiler output, so no shipped card hits it. The build makes every mana
symbol the engine knows but does not implement a named `Unimplemented` cause (exit 2), listed in
`v06.manaCostUnimplementedSymbols` (today `["X"]`; Phyrexian joins it unless rule 7's fall-out happens, §3.4).

## 2. How permanents enter

### 2.1 One entry-choice path (extends D56; walkthrough-gated: decision type, replacement pass, pause/resume)

Today a choice inside the entry replacement pass exists for one case: D56's commander zone choice, where
`ReplacementEngine.Apply` returns `ReplacementOutcome.Ask`, the engine commits nothing, stages the inputs, asks, and at
resume re-runs the pass from the rebuilt base event (I18). Batch 3 needs four more choices made "before the permanent
enters" (614.12a): reveal a card (rule 1), enter as a copy (rule 4), choose a creature type, choose a colour (rule 5). All
four use that same path, generalised:

- **One decision type:** `EntryChoiceRequest(RequestId, PlayerIndex, EntryObjectId, DefinitionId, Kind, Options,
  AllowNone, Description)` with `Kind` one of `reveal`, `copy`, `creatureType`, `color`, and
  `EntryChoiceResponse(RequestId, Choice)` (an object id, a type name, a colour, or none where `AllowNone`). Asked of the
  player the object will enter under (`EntryContext.EntersUnder`), who is "you" in all four texts.
- **Where it is asked:** inside the pass, at the entry replacement that needs it, in 616.1 order: a copy entry first
  (616.1c, mandatory when one applies), then the rest in the order the affected object's controller picks
  (`ReplacementOrderRequest`, as today). The pass stops with `Ask`; nothing is committed (I4, I16).
- **Logging and replay (I8, I18):** the request and the response are logged like every decision. At resume the pass
  re-runs from the rebuilt base event and applies the logged choice; options are recomputed fresh and a choice no longer
  in them is a rejection (I15), never an exception. The outcome is stored only through events: `CardRevealedEvent` (public
  fact, 701.20a), the copy through the existing `CopyIntent` into `AppendReplaced` (I6), and the chosen value on the
  moved object (§2.6).
- **Bots:** the fuzz and play bots answer from the options with the seeded fuzz source, so every arm stays reproducible.

### 2.2 `opponents atLeast` (Spectator Seating, Spire Garden; rule 2)

The condition is already defined (`atLeast` required, positions `activateIf`, `interveningIf`, `unless`, `while`) but
`supported: false`. It becomes supported in every listed position (since 0.27): the count is the opponents the
controller has **now** (102.3, 800.4a: a player who has left the game is no longer an opponent), evaluated on the state
before the move like every other `unless` (manifest `evaluatedOn: stateBeforeTheMove`). An effect that puts the land onto
the battlefield tapped keeps it tapped: `unless` only stops this card's own `enterTapped`, it never untaps. Tests: two
opponents → untapped, one left (others conceded) → tapped, `search` to `battlefieldTapped` with two opponents → tapped.
Ablation: count starting players instead of living opponents, shown failing.

### 2.3 "As this enters, you may reveal a [card selector] from your hand. If you don't, [entry node]" (rule 1; O-15's C2)

General form: an optional cost on a self entry replacement. `{"replaces":"entersBattlefield","scope":"self",
"instead":"enterTapped","optionalCost":{"kind":"reveal","from":"hand","card":<selector>}}`. Meaning: before it enters,
its controller may pay the optional cost; if paid, this replacement does not apply. `optionalCost.kind` is an enum with
`reveal` implemented; `payLife` (shock lands) is declared defined-not-implemented so the shape has its next user named.
The card selector reads hand cards (a new position `revealCard`: types, subtypes, `anySubtypes`, supertypes); "a
Mountain or Plains card" is `{"types":["Land"],"anySubtypes":["Mountain","Plains"]}`, basic or not (Furycalm Snarl
2021-04-16).

- The entering card is never an option: it is not in the hand when the choice is made (it is moving) and the options
  exclude `EntryObjectId` explicitly as well.
- A land entering from hand at the same time: **unreachable today.** No effect moves a card from hand to the battlefield
  (`moveZone` targets permanents, `search` reads the library, a land play moves one card), so nothing can enter
  simultaneously from hand. Stated in INT-27 with the condition that the first such effect adds the test.
- An effect that puts the land onto the battlefield tapped (`search` destination `battlefieldTapped`): the land enters
  tapped whether or not the player reveals, because the reveal only stops this replacement (Game Trail 2016-04-08). The
  player is still asked (the reveal is a legal choice; skipping it would hide a decision), §10 Q2.
- Revealed card and the view (P2): the reveal lasts only as long as the entry needs it (701.20a), and nobody gets
  priority inside the entry, so no seat view is ever taken while the card is revealed. The reveal is therefore **not**
  added to `PlayerView` now; it is a public `CardRevealedEvent` in the log, and the deferred `ViewEvent`s (PLAYER_API §3)
  will carry it to every seat when that minor version comes. Hidden information is unchanged (the card returns to a
  hidden hand). §10 Q3.

### 2.4 "[Selector] enter tapped": other-scope entry replacements (Authority of the Consuls; rule 3; O-15)

General form: `{"replaces":"entersBattlefield","scope":"other","affected":<selector>,"instead":"enterTapped"}` as a
static of a permanent; "creatures your opponents control" is `{"types":["Creature"],"controller":"opponent"}`. Unlike
self entries (D41: synthesized per move from the would-be definition), an other-scope entry is a **stored** replacement
entry from a permanent on the battlefield, found by the existing `Active(state)` loop.

Whether it applies is decided on the object **as it would exist on the battlefield** (614.1d, 614.12): the engine builds
a hypothetical state in which the object is on the battlefield under the controller it will enter under, with the
definition it will have after replacements already applied (a copy, §2.5), its own statics and the existing continuous
effects, and evaluates `affected` through the characteristics view of that state (I10, I21). The state is pure and never
committed (I2, I4). It is rebuilt whenever 616.1f re-runs the pass, so an earlier replacement (a copy, a controller
change) changes the answer. An opponent's land is not affected; your own creature is not.

Tokens: token creation is a replacement sink (I19), so other-scope `entersBattlefield` entries apply to tokens too (an
opponent's creature token enters tapped under Authority, 614.1d covers "[Objects] enter"). This does not touch D41's
token rule, which is about a token's **own** entry replacements (O-16, §2.5).

616.1 both orders (rule 3): an opponent's creature with its own "enters with a +1/+1 counter" entering under Authority
gets both, tapped with the counter, whichever its controller applies first; with its own `enterTapped` the result is
tapped either way. The life watcher ("whenever a creature an opponent controls enters") is the existing watcher path; the
test checks both triggers and the life total. Ablation: decide `affected` on the state before the move (the creature in
hand has no controller on the battlefield), shown failing.

### 2.5 "You may have this enter as a copy of any [selector] on the battlefield" (Masterwork of Ingenuity; rule 4; O-26)

General form: `{"replaces":"entersBattlefield","scope":"self","instead":"enterAsCopy","of":<selector>,"optional":true}`
(the pairing the probe refused; `except` fields as the Clone shape has them). Any permanent type, not only creatures; the
existing creature Clone spell shape stays as it is (it targets at cast, a different rule path) and keeps working.

- **Choice, not targeting** (707.5, 614.12a): an `EntryChoiceRequest` of kind `copy` with the battlefield objects matching
  the selector (any controller, hexproof and shroud irrelevant) and `AllowNone` for "you may". Logged; at resume the
  options are recomputed and a vanished choice is a rejection.
- **616.1c then 616.1f:** the copy is applied first. The pass then recomputes the self entries from the **copied**
  definition (D41 already synthesizes self entries from the would-be definition; the copy changes which definition that
  is) and applies the copied "as enters" / "enters with" / "enters tapped" abilities (707.5). This is 616.1f on an entry
  event, which today runs only for commander events (D56's post-pass); **O-26 closes for entry events**, with the
  non-commander test it asks for: Masterwork copying an Equipment that has "enters tapped" enters tapped; copying one with
  an "as this enters, choose …" makes its own choice (707.5); both orders where two entries remain after the copy.
- **Not copied:** attachment is not a copiable value (707.2), so Masterwork enters unattached (copying an attached
  Lightning Greaves); counters, tapped state and a chosen value (§2.6) are not copied either.
- **Faces:** copying a double-faced permanent copies the face that is up (707.8); copying a transformed Metzali gives a
  copy with Metzali's characteristics and the mana value 712.6d gives a copy of a back face (§4).
- **D41 / O-16 (token copies ignore copied entry replacements):** this path computes self entries from the would-be
  definition, copy included, so it *can* lift O-16 if token creation also runs `ApplyRemainingSelfEntries`. I propose to
  lift it in this batch (one path; close O-16 with a test that a token copy of a creature with "enters with a +1/+1
  counter" enters with it), and to keep O-16 open instead if the digest (§9.3) shows any non-batch game change it does
  not explain. §10 Q1.
- D42(2) (614.12 reads the definition, not a battlefield "lose all abilities") stays for self entries: the hypothetical
  state of §2.4 could lift it, but no batch card needs it and it widens the digest. Named as a follow-up, not opened.

### 2.6 "As this enters, choose a [creature type | colour]" and the `chosen` reference (Urza's Incubator; rule 5)

General form: a self entry replacement `{"replaces":"entersBattlefield","scope":"self","instead":"choose",
"choose":"creatureType"|"color"}` (614.1c), and a value `{"chosen":"creatureType"}` / `{"chosen":"color"}` allowed
wherever a selector lists `subtypes`, `anySubtypes`, `colors` or `anyColors` (since 0.27).

- **Asked** as an `EntryChoiceRequest` of kind `creatureType` (options: every creature type of 205.3m, read from the
  vendored `docs/cr/cr-205.3-subtypes-20261106.json` through `SubtypeTable`; data, not code, I9) or `color` (W, U, B, R,
  G). Made right as it enters, before continuous effects apply or anything triggers (Urza's Incubator 2004-10-04).
- **Stored** on the object as `ChosenType` / `ChosenColor` (new `GameObject` fields, `JsonIgnore` when default so old logs
  stay byte-stable, I13/P6-style). Not a copiable value (707.2): a copy entering makes its own choice (707.5), and a
  chosen value is cleared when the object leaves the battlefield (400.7).
- **Bound before evaluation (I21):** a `chosen` value in an ability's selector is replaced by the source object's stored
  value when the effect is collected, so selector evaluation still reads only the characteristics view and a constant.
  Two Incubators naming Dwarf are cumulative (each binds its own source: {4} less). Unbound (no choice was made, e.g. the
  source was not on the battlefield) matches nothing.
- Public: the chosen value is on the permanent in the seat view (`ViewObject.Chosen`), since every player knows it.

## 3. Mana

### 3.1 Restrictions and riders on any `addMana` (Fíli and Kíli, Carnelian Orb; rule 6; walkthrough-gated: mana payment)

- **Schema:** two optional slots on every `addMana` (since 0.27): `spendOnly: {"cast": <selector>}` ("spend this mana
  only to cast [selector] spells") and `rider: {"spentOn": <selector>, "grantKeyword": <keyword>, "duration":
  "untilEndOfTurn"}`. The spell selector reads a new position `spellSpent` (types, subtypes, `anySubtypes`, `anyOf`).
  Fíli and Kíli: `{"cast":{"anyOf":[{"subtypes":["Dwarf"]},{"subtypes":["Equipment"]},{"subtypes":["Saga"]}]}}`;
  Carnelian Orb: `{"spentOn":{"types":["Creature"],"subtypes":["Dragon"]},"grantKeyword":"haste",...}`.
- **The pool keeps strings with the mana (106.4, 106.6):** `ManaPool` gains `Tagged`, a list of piles
  `(Color, Count, SourceDefinitionId, AbilityIndex)` that name the restriction or rider by reference (pure data, I2);
  untagged mana keeps the six counts. `Tagged` is `JsonIgnore` when empty, so every existing log and `ManaPoolSetEvent`
  is byte-identical. Tagged mana empties with the pool (106.4) like any mana.
- **Spending:** a restricted pile can pay only a cast spell whose characteristics at 601.2h match (never an ability
  cost); a rider pile pays anything. Which pile pays which symbol is the payer's choice (601.2h): `ManaPaymentRequest`
  and `AbilityManaPaymentRequest` list the piles, the response may name them (`FromPiles`); when it does not, the engine
  applies a fixed default (restricted piles first where legal, then rider piles, then untagged) and writes the result into
  the logged payment, so replay never re-decides (I8). `Payable` and the `ManaSourcesRequest` offer (D68) count a
  restricted pile only where it is legal.
- **Rider (Carnelian Orb 2022-06-10):** if rider mana pays any part of the total cost (additional and alternative costs
  included) of a spell that **is** a Dragon creature spell when the mana is spent, the stack object records the grant;
  a spell that becomes a Dragon later does not get it. On resolution the permanent the spell becomes gets haste until
  end of turn (400.7a) as a continuous effect from the Orb's grant. Tests: Dragon creature spell → hasty; non-Dragon
  spell paid with it → no grant, payment legal; Fíli's mana refused for a non-Dwarf creature (a rejection, I15) and
  accepted for an Equipment.

### 3.2 "Add one mana of any colour that [selector] could produce" (Exotic Orchard; rule 6)

Schema: `addMana` with `couldProduce: <selector>` in place of `color` (`color` stops being required when `couldProduce`
or `combinations` is present: a loosening, so every v0.26 file still loads, I13). Exotic Orchard:
`{"of":"permanent","types":["Land"],"controller":"opponent"}`.

The colours are computed by a least fixed point over the lands the selector picks (106.7; Exotic Orchard 2009-02-01):
start every land at the colours its mana abilities name by themselves (`color`, `orColors`, `combinations`, any colour,
commander identity), ignoring activation costs and restrictions; then add to each `couldProduce` land the union of its
referenced lands' current sets; repeat until nothing changes. Starting from empty means lands that only reflect each other
never invent a colour (no loop), and one land that defines a colour by itself feeds the others. Colourless is never in
the result. No effect today replaces mana production, so "apply replacement effects" is vacuous now; the function takes
the replacement hook as an input so the first such effect feeds it. An empty result: the ability can be activated and
adds nothing, and `Payable` agrees. Ablation: start from "all colours" (the greatest fixed point), shown failing on two
facing Orchards.

### 3.3 Fixed combinations (Rugged Prairie)

`addMana` slot `combinations: [["R","R"],["R","W"],["W","W"]]` (since 0.27): the activating player picks one at
resolution. `ManaChoiceRequest` gains `Combinations` (one entry per legal combination; the existing `Options` path stays
for single colours). Logged as today.

### 3.4 Hybrid in every mana cost and cost (Dwalin, Rugged Prairie; rule 7)

- `ManaCost` gains `Hybrid`, a list of `(A, B)` symbols where `B` is a colour or a generic number (`{R/W}` = R|W,
  `{2/W}` = W|2). `Parse`/`ToString` round-trip; the manifest's `manaPattern` admits `\{[WUBRG]/[WUBRG]\}` and
  `\{2/[WUBRG]\}` (since 0.27); costs of activated abilities use the same type, so hybrid works in both.
- Characteristics: each hybrid symbol is each of its colours (107.4e, 202.2d); mana value counts its largest component
  (202.3f: `{R/W}` 1, `{2/W}` 2); colour identity takes both colours (903.4).
- Payment (601.2h): each hybrid symbol is paid as one of its halves; the payer chooses (`HybridAs` in the payment
  responses, one entry per symbol). With no entry the engine picks the first payable half in symbol order and writes the
  pick into the logged payment (I8). `{2/C}` is payable with one mana of that colour or two of any type.
- Cost modifiers: a generic reduction (Urza's Incubator) reduces only the generic part (118.7a), so Dwalin under an
  Incubator naming Dwarf costs `{R/W}`. 118.7e (a reduction by a hybrid amount) has no user and is not built.
- Phyrexian (107.4f): it does not fall out of this path (it adds a life payment, an alternative half that is not mana),
  so it is rejected by name as an `Unimplemented` cause (F1) and opened as **O-45**.
- Tests: Dwalin cast for `{1}{R}` and for `{1}{W}`; mana value 2; identity R+W; Rugged Prairie's `{R/W}, {T}` paid with W;
  ablation: mana value counting each hybrid symbol as 2, shown failing.

### 3.5 Conditions in `activateIf`, also on mana abilities (Sunbillow Verge, Temple of the False God; rule 8)

- `controls` at `activateIf` takes any selector and `atLeast` (since 0.27; `while` has had any selector since 0.25 and
  `interveningIf` since 0.26), so "a Mountain or a Plains" (`anySubtypes` at `conditionObject`) and "five or more lands"
  work; `opponents atLeast` too (§2.2). Checked by the same `TriggerConditionHolds` view-based evaluation as the other
  positions, replacing the definition-id-only `IfControlsDef` check.
- **On a mana ability** it is still a mana ability (605.1a: the criteria do not mention restrictions); activation follows
  602.2 (605.3), and a player "can't begin to activate an ability that's prohibited from being activated" (602.5). So a
  mana source whose `activateIf` is false is not offered in `ManaSourcesRequest` while paying (601.2g, D68), `Payable`
  agrees, and a direct activation is a rejection (I15). **Citation note (audit):** the ruling cites 602.5b, which is about
  restrictions that persist when control changes; the rule that carries "activate only if" is **602.5 with 605.3 and
  605.1a**. INT-34 records it with that citation and notes the ruling's 602.5b as weaker.
- Tests: Temple with four lands (no mana, not offered, not payable) and five; Sunbillow Verge with only a non-basic Plains
  (offered).

## 4. Faces and `transform` (Path of Mettle // Metzali; rule 9)

- **Data:** `layout: "dfc"` (the engine's value for a transforming double-faced card; Scryfall's `transform`) becomes
  implemented with `faces: [front, back]`; each face is a card-shaped object (name, manaCost on the front only, types,
  subtypes, supertypes, colors, power/toughness, keywords, abilities, text). `faces` leaves `unsupportedCardKeys` for
  `dfc` only; `mdfc` and `split` stay in `layoutsDefinedNotImplemented`.
- **Registration** follows the adventure pattern (D46): the back face is a second registered definition linked to the
  front (`BackFaceId` / `FrontFaceOf`); the deck lists the front.
- **Object:** `GameObject.Transformed` (`JsonIgnore` default false) and `TransformCount`. The face that is up chooses the
  definition the characteristics view starts from: printed characteristics, not a layer effect (I10, I21). Outside the
  battlefield and the stack only the front exists (712.6a): leaving the battlefield makes a new object with the front up
  (400.7). Mana value of a transformed permanent: its front face's (712.6d). Colour identity: both faces (903.4d).
- **`transform` effect** (701.27a): flips `Transformed` on the same object (701.27c: effects keep applying, counters,
  damage and attachments stay) via a new `TransformedEvent` (a fact, I3; a pure update, I4). 701.27g: the stack item
  records the source's `TransformCount` when the ability is put on the stack; at resolution the permanent transforms only
  if the count is unchanged. Test: a second transform trigger resolving after the first does nothing.
- **Copies** use the face that is up (707.8, §2.5).
- **723 "prepare" later (batch 5), additive:** preparation is a designation plus a spell copy in exile, not a face that
  turns over. It takes a new layout value and a `Prepared` designation on the object; nothing in the `dfc` path changes,
  and the faces list and face definitions are reused for its spell half. So batch 5 is a minor schema step (I13).

## 5. The Path of Mettle pieces, as general rules (rule 10)

- **"Damage to each [selector]"** in any ability: `damage` with `target: <selector with "mode":"each">`, the shape the
  shorthand `eachCreatureOpponentsControl` already expands to (`{"controller":"opponent","mode":"each","of":"permanent",
  "types":["Creature"]}`). The shorthand is **kept as an alias** (v0.26 files use it, I13 forbids removing it) but its
  spell-only special case (`SpellOnlyTargets`) goes: it is one general path for spells, triggers and activated
  abilities. One event per recipient, one damage each (rule 10: not one per keyword).
- **Keyword filters:** selector fields `anyKeywords` (has at least one) and `notKeywords` (has none of them), reading the
  derived keywords of the characteristics view (I21). "Doesn't have first strike, double strike, vigilance, or haste" is
  `notKeywords: [four]`.
- **"Whenever you attack with at least N [selector]"** (508.3d): `trigger: {"on":"attacks","controller":"you",
  "atLeast":2,"attacker":<selector>}`: fires once when attackers are declared if at least N declared attackers you
  control match the selector at that moment. Creatures put onto the battlefield attacking never count (508.3a).
- **"Attacked this turn":** `GameObject.AttackedTurn` (turn number when declared as an attacker; `JsonIgnore` default),
  set by the declare-attackers event; selector field `attackedThisTurn: true`. Removal from combat keeps it; a creature
  put onto the battlefield attacking never gets it (no such effect today; stated).
- **Random choice among a [selector]:** a selector mode `random` (`{"mode":"random","among":<selector>}`) usable as an
  effect target where the manifest says. It is not targeting (hexproof does not stop it). At resolution the engine draws
  from the seeded RNG in state and logs `RandomChosenEvent(Seq, Among, Chosen, NewRngS)` (I8, the `DiceRolledEvent`
  pattern), then applies the effect in the same resolution, so nobody acts between. An empty `among` does nothing.
  `destroy` becomes legal in an activated ability with this target (and `targetCreature`).
- Tests: Path's entry trigger with mixed creatures (one damage to each lacking all four); transform after two hasty
  attackers and not after one hasty plus one plain; Metzali's random destroy picking a hexproof attacker and not killing
  an indestructible one; replay from the log gives the same pick. Ablation: draw the random pick from a fresh RNG not in
  state, shown failing replay.

## 6. 616.1 cases with both orders

1. Furycalm Snarl not revealed, put onto the battlefield tapped by `search` → tapped; revealed → still tapped (the move's
   tapped instruction is not this replacement). Plus a second applicable entry (an opponent's Authority-style entry does
   not apply to lands; use a self "enters with" helper) applied in both orders → same result.
2. Authority of the Consuls with an opponent's creature that has its own "enters with a +1/+1 counter" (and, separately,
   its own `enterTapped`): both orders → tapped with the counter.
3. Masterwork copying an Equipment with "enters tapped", and one with "enters with a counter" plus a second remaining
   entry: copy first (616.1c), then the copied entries in both orders (616.1f) → same result.

## 7. Carried findings

### 7.1 Checker smoke (`CheckCard.cs`, R-5 / K3)

- **Sejiri Merfolk and Summit Apes, the cause:** both have a self static gated on controlling a basic land of a colour
  their own cost does not have (Sejiri, blue, gated on a Plains; Summit Apes, green, on a Mountain). The self-static check
  skips basic-land gates on the assumption that "the deck's lands meet it" (`CheckCard.cs` ~1373), but `Lands()` (~209)
  stocks only the colours of the card's own cost, so the gate land never enters and `AssertSelfStaticsLive` throws "does
  not apply to its own source". Fix: stock one of each gate basic in the smoke deck and play it before the check (a
  white Plains-gated card passed in my probe for exactly this reason).
- Drive a self `becomesTapped` (attack, or tap through its own ability), a `becomesTarget` (a helper spell targeting it)
  and a watcher `becomesTapped` (tap another permanent) onto the stack, and resolve them.
- Never block a menace attacker with one creature (702.111b): the smoke's blocks (~663, ~932, ~1094 use one
  `BlockAssignment`) block with two helpers or not at all.
- Never cast a sorcery outside its timing (307.1): sorcery-speed casts only in a main phase with an empty stack.
- One shape file per fixed case in `src/MtgEngine.Tests/data/shapes/` (the existing gate).

### 7.2 Triggered damage to a chosen target (K3)

`targetCreature` and `targetAny` (115.4: creatures, players, planeswalkers, battles) join `v06.triggerShapes.damage`
(since 0.27), through the one `TriggerTargetLegal` path, ward at placement as D70. Note: the top-level legacy
`triggerShapes` in the manifest still lists `damage: [eachOpponent, eachPlayer, you]` while `v06.triggerShapes` has
`self` and `triggerPlayer` too; the build either derives both from the dispatch tables (I12) or states why the legacy
list is frozen.

### 7.3 J1/J2 and K4

- J1/J2: an opponent's hexproof creature (702.11b) and a shroud creature (702.18a) are not offered as a triggered
  ability's target; the `SkipUntargetable` ablation shown failing.
- K4: `COMPILER_README.md` gets a table, per trigger event, of whose player `triggerPlayer` is (for `becomesTarget`, the
  controller of the targeting spell or ability).

## 8. PlayerApi, schema, versions

- **PlayerApi 1.1.1 → 1.2.0 (minor, PLAYER_API.md's own rule: adding a member is minor):** `EntryChoiceRequest` /
  `EntryChoiceResponse`; `ManaChoiceRequest.Combinations`; tagged piles, `FromPiles` and `HybridAs` on the two payment
  requests and their responses; `ManaCost.Hybrid`; `ViewObject.Chosen` and `ViewObject.Transformed` (the face that is up
  is public). **D67's combat preview therefore takes 1.3.0**, the next minor; the PLAYER_API.md note says so.
- **Schema v0.27, additive** (I13), with a schema-diff, `since: "0.27"` on every new key and value: `optionalCost`,
  `scope: other` + `affected`, `instead: choose` + `choose`, `enterAsCopy` with `entersBattlefield`, the `chosen` value,
  `spendOnly`, `rider`, `couldProduce`, `combinations`, hybrid in `manaPattern`, `controls`/`opponents` positions,
  `layout: dfc` implemented with `faces`, `transform`, `anyKeywords`, `notKeywords`, `atLeast`/`attacker` on `attacks`,
  `attackedThisTurn`, selector mode `random`, `each` selectors as damage targets, the new positions (`revealCard`,
  `spellSpent`). `color` on `addMana` becomes optional only alongside `couldProduce`/`combinations`. A v0.26 file can no
  longer load: nothing. `Test_B3_VersionGates` checks each key is refused at 0.26 and accepted at 0.27.
- Manifest regenerated from the dispatch tables (I12); engine 0.3.38; `dist/engine-player-0.3.38/` and
  `dist/engine-checkcard-0.3.38/`; contract pack refreshed (new schema and schema-diff, capabilities, COMPILER_README).

## 9. Tests, fuzz and the digest plan

1. Every scenario test calls `FuzzTests.ValidateState` and asserts replay-from-log equality; each of rules 1–10 has a
   test pinned to its INT entry and an ablation shown failing (named above per section).
2. **Fuzz arm "batch 3":** decks carrying the 15 cards plus the stage set, with Authority and the reveal lands on
   opposite seats (so other-scope entries and entry choices fire), a Dragon for the Orb, Dwarves for Fíli and Kíli and the
   Incubator, and enough attackers for Path of Mettle; the bots answer `EntryChoiceRequest` and hybrid/pile choices from
   the seeded source. 1000 games in gate 1 as today.
3. **Digest plan (H2's lesson):** run the existing 1000-game fuzz at 0.3.37 and 0.3.38 with the same seeds and compare
   per-game digests. Expected: every non-batch game identical (new fields are default-omitted, no new decision is asked
   of non-batch cards, the RNG is drawn only by the random selector). Any changed non-batch game is explained by its real
   cause in the report; the one change I expect is the O-16 lift (§2.5) wherever a token copy has an entry replacement,
   and if any change is not explained by it, O-16 stays open and the lift comes out.

## 10. Questions for the reviewer

1. Lift D41's token exclusion (O-16) in this batch through the copy path (§2.5), or keep it open?
2. Ask the reveal even when the move already puts the land onto the battlefield tapped (faithful; a pointless reveal
   costs only information)? The alternative skips the question there.
3. Leave the revealed card out of `PlayerView` because no view is taken during the reveal (§2.3)?
4. One DECISIONS entry (D71) for the whole batch, or three (D71 entry choices and other-scope entries, D72 tagged mana and
   hybrid payment, D73 faces)?
5. The default pile order when a payment names no piles (restricted, then rider, then untagged) — fine, or should the
   engine ask whenever tagged mana could pay (more questions for bots)?
6. Keep `eachCreatureOpponentsControl` as an alias of the general `each` form rather than retire it (v0.26 files use it)?
7. Other-scope entries applying to tokens (an opponent's creature token enters tapped under Authority): confirm.

## 11. IDs reserved

D71 (and D72–D73 if Q4 says three); INT-27..INT-36 for rules 1–10 (INT-34 with the 602.5 / 605.3 / 605.1a citation
note); O-45 Phyrexian mana. Not in scope (named): Lorehold Archivist and 723 (batch 5); `mdfc` and `split` beyond the faces
data; "spend as though", convoke, improvise, delve (R-7); O-27's other amounts; the combat preview (Next item 4, PlayerApi
1.3.0).
