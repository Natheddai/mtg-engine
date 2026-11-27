# Walkthrough — Searching a library (CR 701.23, 701.24, 401)

Ruling 2b38e8b H2. Docs only: **no code until this is approved**. It adds decision types, routes new library moves through
`AppendReplaced`, and stages a remainder across 616.1 pauses, all on CLAUDE.md's walkthrough list (§9). Base: engine 0.3.15
(slice H1). Questions for the reviewer are marked **Q**. Sources: level 1 = CR 2026-11-06 (`docs/cr/MagicCompRules_20261106.txt`),
quoted from the local file.

**Card text.** I have not copied any Oracle text from memory. Where this file says what a card needs, it uses only what ruling
2b38e8b states (Arid Mesa's cost and "Mountain or Plains card" filter, Cultivate's split, Dwarven Recruiter's "any number…,
then put them on top in any order"). Everything else is marked *to confirm*. **Please paste the compiler's text for all seven
cards** (Arid Mesa, Cultivate, Dwarven Recruiter, Open the Armory, Rampant Growth, Steelshaper's Gift, Sylvan Tutor) with
the approval, and I'll check §7's table against it before any code.

## 0. The gap today
- No effect node searches a zone, and no decision lets a player choose cards from a library.
- Selectors can't name a card in a library: `CandidateKind` is `Permanent | Player | Spell`. The selector field `zone` exists
  for `target`/`effectCount`/`conditionObject` only.
- `subtypes` means "has all of these" (`Selectors.Matches`), so "a Mountain or Plains card" can't be written. G1's `anyTypes`
  is any-of for card types only.
- `ShufflePlayer` (`State.Rng.Shuffle` → `LibraryShuffledEvent` with the full resulting order and the new RNG state) exists,
  but only engine procedures call it: no card instruction shuffles.
- Nothing places several cards on top of a library in a chosen order (`MoveZone(toTop:)` moves one card).

## 1. The rules (level 1)
- **701.23a:** to search, "look at all cards in that zone (even if it's a hidden zone) and find a card that matches the given
  description."
- **701.23b:** searching a hidden zone "for cards with a stated quality", the player "isn't required to find some or all of
  those cards even if they're present".
- **701.23d:** searching a hidden zone "simply for a quantity of cards" (such as "a card"), the player must find that many,
  "or as many as possible".
- **701.23e:** found cards aren't revealed unless the instruction says so.
- **701.23h:** several search instructions before one shuffle are one search.
- **701.23i:** simultaneous searches decide in APNAP order. None of the seven cards does this, so it's out of scope (§10).
- **701.24a:** shuffling randomizes so that no player knows the order.
- **701.24b:** "search…, shuffle that library, then put some or all of the found cards…in a certain position in that
  library": the found cards "aren't included in the shuffle, even though they remain in the library at that time".
- **701.24e:** shuffling a library of zero or one cards is still a shuffle.
- **701.24g:** a shuffle at the same time as a placement gives "a shuffled library that's randomized except that the object is
  in the specified position".
- **401.2:** players can't look at or change the order of a library. **401.4:** cards put in one position at the same time are
  arranged by their owner, who doesn't reveal the order. **400.2:** library and hand are hidden zones.
- **107.1c:** "any number" means any positive number or zero. **609.3:** an impossible effect "does only as much as possible".
- **605.1a:** an ability whose cost or effect moves a card to or from a library is never a mana ability, so a fetch land's
  ability uses the stack.
- **118.3 / 119.4:** paying life needs a life total at least that large. **701.21a:** sacrifice moves your permanent to its owner's
  graveyard.
- **205.3i / 205.4c:** Mountain and Plains are basic land *types*. A "basic land card" has the supertype Basic. A land with a
  basic land type but no Basic supertype is nonbasic (Plateau, Cinder Glade).

## 2. The search is a decision
- **New decision type `SearchLibrary`:**
  `SearchLibraryRequest(RequestId, PlayerIndex, SourceStackId, LibraryOwner, Cards, Eligible, Min, Max, Purpose)`.
  - `Cards`: every card in the library, in library order (701.23a, look at all).
  - `Eligible`: the ids matching the filter (§7), computed when the request is made.
  - `Min`/`Max`: §3.
  - `Purpose`: a text label ("found cards go to your hand"), for the UI only.
  - Response: `SearchLibraryResponse(RequestId, PlayerIndex, ImmutableArray<int> Found)`. It's accepted only when `Found` is
    distinct, is a subset of `Eligible`, and `Min ≤ |Found| ≤ Max`. Anything else is a rejection (I15), never an exception.
- **Who sees what.** The engine is the referee. The log holds the full truth (I8), so replay works: the request, the answer as
  `DecisionLoggedEvent`, every move and the shuffle's resulting order. The request goes to the searcher only (its
  `PlayerIndex`), so `Cards` is shown to that player alone (401.2 doesn't bind a searcher, 701.23a). An opponent learns:
  - how many cards were found (401.3: library size is public);
  - each card that goes to a public zone (the battlefield);
  - each revealed card (§5).

  A card going to hand unrevealed stays hidden (701.23e). Hiding that from an opponent's client is a view concern outside the
  engine, as it already is for hands. **Q1:** confirm the engine needs no redacted per-player view in this slice (it has
  none today).
- **Fresh at resume (I18).** `Eligible` is computed when the request is made and checked again against the live library at
  submission. Nothing can change the library between the two (no priority passes during resolution), but a 616.1 pause
  *after* the answer (§4) recomputes its remainder from the answer and the live state, never from a snapshot.

## 3. "Up to", "any number", and failing to find
- Each of the seven filters names a stated quality: a card type, a subtype or the Basic supertype, as ruling 2b38e8b and §7
  describe them. So under 701.23b the searcher may always find fewer, even zero. Hence:
  - "a [quality] card" / "[n] [quality] cards" → `Min = 0`, `Max = n`;
  - "up to n [quality] cards" → `Min = 0`, `Max = n`;
  - "any number of [quality] cards" → `Min = 0`, `Max = |Eligible|` (107.1c).
- `Max` is capped by `|Eligible|` (609.3).
- **701.23d's forced find** ("a card", no quality) sets `Min = min(n, |library|)`. None of the seven cards uses it. The node
  supports it (`quantity` with no filter) so the rule has a home, and a test pins it.
- A search that finds nothing still shuffles when the instruction says to (701.24d/e: the shuffle is its own instruction).

## 4. Destinations
- **Hand** (to confirm per card): `MoveZone(Library → Hand)`, routed through `AppendReplaced` like every zone change (I5, I6).
  The new object is a new card (400.7).
- **Battlefield, untapped or tapped:** `MoveZone(Library → Battlefield, tapped:)`. The `tapped` flag already exists, and the
  found card's own entry replacements apply (614.12, C1). An Arid Mesa that finds Radiant Summit with fewer than two basics
  puts it in tapped. An "untapped" instruction doesn't override the card's own entry replacement.
- **Top of the library in a chosen order** (Dwarven Recruiter, per the ruling: "any number…, then put them on top in any
  order"). Under 701.24b the found cards stay in the library and aren't shuffled, then they're placed on top, so **no zone
  change happens** (no `ObjectMovedZoneEvent`, no new objects, nothing for `AppendReplaced`).
  - Plan: a second decision, `ArrangeLibraryTopRequest(…, Cards = Found)`, answered with an order. Then **one**
    `LibraryShuffledEvent` whose `ResultingOrder` is the chosen order followed by the shuffle of the rest (701.24g's
    "randomized except that the object is in the specified position"). Only the rest consumes RNG.
  - With one found card the arrangement isn't asked, and with zero the library is shuffled normally.
  - **Q2:** one shuffle event carrying the arrangement (my plan: I8's "full resulting order" already covers it, and the
    applier stays mechanical, I4) or a new `LibraryArrangedEvent` after the shuffle? The arrangement decision itself is logged
    either way.
- **Cultivate's split** (per the ruling: two cards, one to the battlefield tapped and one to hand). Plan:
  1. search (`Min 0`, `Max 2`, basic land cards);
  2. reveal both (§5);
  3. with two found, a third decision, `AssignFoundCardsRequest(…, Cards, Slots = [battlefieldTapped ×1, hand ×1])`, answered
     with which card goes where; with one found, the same request with one card and both slots, so the player picks the slot;
  4. the moves, as **one trigger group** (I22: one instruction, so watchers see one event);
  5. the shuffle.
  - **Q3 + card ruling to fetch:** the one-card case needs Cultivate's official ruling (level 2). I believe it lets the player
    choose either destination, but I won't build it from memory. Please fetch it.
- **Order of instructions (608.2c):** moves come before the shuffle when the text says "put…, then shuffle". Dwarven Recruiter
  is the 701.24b case (shuffle, then place).
- **616.1 pauses.** Any move here can pause for a replacement order (for example a found land with two entry replacements).
  The rest of the resolution is staged as a remainder (the remaining assignments, the shuffle and the arrangement), and at
  resume it's computed fresh from the logged answers and the live state (I18). This is new staging on the walkthrough list
  (§9). It reuses the pattern of `DamageSetRemainder` (G1) and G0's countered-spell tail.

## 5. Reveal
- Only when the instruction says so (701.23e; to confirm per card from the pasted text). New fact
  `CardsRevealedEvent(Seq, Player, ImmutableArray<int> Ids, int? CauseStackId)` (701.20a).
- It's not a zone change (701.20b), and no applier change beyond recording it. Nothing in the vocabulary triggers on a
  reveal, so it's a logged fact only, which keeps replay exact.

## 6. The shuffle: RNG from state, logged
- A card instruction "then shuffle" calls `ShufflePlayer(owner)`. That's `State.Rng.Shuffle` (SplitMix64, seeded in
  `GameState`, so I1 holds) and `LibraryShuffledEvent` with the full resulting order and the new RNG state (I8).
- One event per shuffle instruction, even for 0 or 1 cards (701.24e). A search with no "then shuffle" doesn't shuffle.
- **701.23h:** a card that searches twice before one shuffle searches once. Not needed by the seven, so the node takes one
  search.

## 7. Filters and the selector each needs
| Card | Filter (what the ruling states / *to confirm*) | Selector | Destination |
|---|---|---|---|
| Arid Mesa | "Mountain or Plains card" (ruling) | `of:card, zone:library, controller:you, anySubtypes:[Mountain, Plains]` | battlefield (*to confirm* untapped) |
| Cultivate | basic land cards, two (ruling) | `of:card, zone:library, controller:you, types:[Land], supertypes:[Basic]` | split §4 |
| Rampant Growth | *to confirm* (I expect a basic land card) | as Cultivate | *to confirm* (battlefield tapped?) |
| Dwarven Recruiter | "any number of" Dwarf cards (ruling paraphrase; *to confirm*) | `…, subtypes:[Dwarf]` | top, any order (ruling) |
| Sylvan Tutor | *to confirm* (I expect a creature card) | `…, types:[Creature]` | *to confirm* (top?) |
| Steelshaper's Gift | *to confirm* (I expect an Equipment card) | `…, subtypes:[Equipment]` | *to confirm* (hand?) |
| Open the Armory | *to confirm* (I expect "Aura or Equipment") | `…, anySubtypes:[Aura, Equipment]` | *to confirm* (hand?) |

- **New `CandidateKind.Card`:** a card in a library, with a `CharView` built from its **printed** characteristics (types,
  subtypes, supertypes). No layer applies in a library (continuous effects from statics reach the battlefield only, and no
  vocabulary effect reaches a library), so the view is the definition. I21 holds: `Selectors` still never calls `Derived*`.
- **New field `anySubtypes`** (has at least one of these), the subtype twin of G1's `anyTypes`, at position `search` only. It's
  per-value gated with `valuesSince` (D48). "Mountain or Plains card" is a **subtype filter, not a name**, so a nonbasic
  Plateau (Mountain Plains) or Cinder Glade (Mountain Forest) qualifies, and a test pins both.
- **Arid Mesa's cost** is tap, pay 1 life, sacrifice this. All three cost kinds exist (`tap`, `payLife`, `sacrifice` self). It's
  activatable only with life ≥ 1 (118.3, 119.4). It isn't a mana ability (605.1a), so it uses the stack through the B1 path.
  The search happens at resolution, when the land is already in the graveyard; the ability exists independently of its
  source (113.7a), and its controller (the B1 stack item's) searches.

## 8. Schema and version
- **Schema v0.15** (MINOR: new node and fields, so `schema-diff` against v0.14 reports `versionOk: false`, I13).
- New effect node `search`:
  - `selector`: as §7, position `search`;
  - `quantity`: `one` | `upTo n` | `anyNumber` | `exactly n` (701.23d);
  - `reveal`: bool;
  - `then`: one of:
    - `{ "to": "hand" | "battlefield" | "battlefieldTapped" }`;
    - `{ "split": [{ "count": 1, "to": "battlefieldTapped" }, { "count": 1, "to": "hand" }] }`;
    - `{ "to": "libraryTop", "order": "chosen" }`;
  - `shuffle`: `"after"` | `"beforePlacing"` (701.24b) | absent.
- Positions: spell effect and activated-ability effect (Arid Mesa). A creature's ETB trigger would be the trigger effect
  position (Dwarven Recruiter, *to confirm*).
- New selector field `anySubtypes` (since 0.15). The manifest is generated from the loader's tables (I12) and the contract
  pack ships `card-dsl.v0.15.json` plus `schema-diff-v014-v015.json`.
- **Q4:** one `search` node with `then` variants (my plan, one resolution path) or one node per destination?

## 9. Touches on CLAUDE.md's walkthrough list
- **Decision types:** `SearchLibrary`, `ArrangeLibraryTop`, `AssignFoundCards` (new requests and responses, JSON-registered
  like the others; `Test_B1_EveryDecisionType_IsJsonRegistered` grows).
- **`AppendReplaced`:** every library → hand and library → battlefield move is routed (I6). No new routed kind: they're
  ordinary zone changes. The libraryTop placement is not a move (§4).
- **Pause/resume staging:** the search resolution's remainder across 616.1 pauses (§4), new and computed fresh (I18).
- **`ReplacementEngine` / `ReplacementOrder`:** no change planned. Moves arrive as ordinary proposals.
- Not touched: layers (`LayerOf`/`DependencyOrder`), copy effects, instead emissions.
- Also: `Selectors` (new candidate kind and field, I21 scan unchanged), the v0.6 checker tables, describe, check-card (a
  search smoke: cast, answer with the first eligible card, `ValidateState`), the fuzz bot (answers with a seeded choice).

## 10. Tests (each: `FuzzTests.ValidateState` + replay-from-log equality)
- Replay matters most here, because the choices are hidden. Every test rebuilds from the log and compares states. A decoy
  replays a log whose `DecisionLogged` answer was edited and must fail (the answer, not a re-derivation, drives replay).
- **Failing to find:** a search with eligible cards present, answered with none: no move, shuffle logged. A forced 701.23d
  search: `Min` enforced, answering fewer is a rejection.
- **Response validation:** a non-eligible id, a duplicate, or too many are each a rejection (I15).
- **Each destination:**
  - hand: hidden, no reveal event unless `reveal`;
  - battlefield untapped;
  - battlefield tapped;
  - a found Radiant Summit still enters tapped with fewer than two basics (614.12).
- **Dwarven Recruiter shape:** three Dwarves found and arranged C, A, B. The top three are C, A, B. The rest is a permutation of
  the remaining cards, and the RNG advanced exactly as one shuffle of `|rest|` cards. With 0 or 1 found, no arrangement
  request.
- **Cultivate shape:** two found, both assignments; one found, each slot; zero found. One trigger group (a leaves/enters
  watcher fires once, I22).
- **Arid Mesa:**
  - pay 1 life and sacrifice;
  - finds Plateau, and finds Cinder Glade (subtype, not name);
  - doesn't find a Forest or Island;
  - can't activate at 0 life (118.3, a rejection).
- **616.1 both orders:** a found land with two entry replacements pauses, and both orders resume to the same remainder
  (assignments, shuffle).
- **Ablations:**
  - `EligibleFromRequest` (validate against the stale request list instead of the live library) breaks a staged-resume test;
  - `ShuffleFoundToo` (include found cards in a 701.24b shuffle) breaks the Recruiter test;
  - `NameNotSubtype` breaks the Plateau/Cinder Glade test.
- **Fixture:** the compiler corpus rerun; the seven cards' verdicts change once the compiler emits `search`.

## 11. Questions and card rulings to fetch
- **Q1:** no redacted per-player view in the engine (§2).
- **Q2:** one shuffle event carrying the arrangement, or a separate arranged event (§4).
- **Q3:** Cultivate's one-card case, from its official ruling (§4).
- **Q4:** one `search` node with `then` variants (§8).
- **Q5:** each card's exact text, so I can complete §7's table (destinations, reveal, "up to" wording, and whether Dwarven
  Recruiter's search is an ETB trigger).
- **Card rulings to fetch (level 2):** Cultivate (one or zero found), Dwarven Recruiter (zero found; order hidden from
  opponents, 401.4), Arid Mesa (sacrificed as a cost, then the search at resolution).

## 12. Out of scope
- Searching for an opponent's library or several players at once (701.23i).
- "Search outside the game" (701.23j).
- Search-replacing effects (701.23f, Aven Mindcensor).
- Shuffle or search triggers (none in the vocabulary).
- A card that searches twice before one shuffle (701.23h).
