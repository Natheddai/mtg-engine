# Walkthrough — Card text with every ability, ability sentences, named search cards (+ release check)

Status: **design only, no code.** For review before the build. Engine 0.3.38 / schema v0.27 / `PlayerApi` 1.2.0 →
proposed 0.3.39 / v0.27 (unchanged) / 1.3.0. Mandate: `rulings/ENGINE-2026-12-12-72e517c-card-text.md` (this PR's first
commit, verbatim from mtg-reviewer `main` `09ab868`), branched from engine `main` `d4d8d32` (batch 3's merge). Read for
this slice: the whole of `docs/INVARIANTS.md` (it touches a decision type's fields), `docs/PLAYER_API.md` §2a and §7,
D71–D73.

**In plain terms:** I printed the engine's card text for all 110 supported cards of the four decks (the newest relay,
`compiler-decks-87975a7`). Every ability you pay to use is missing, as the ruling found, so Sol Ring, Hedron Archive,
Arcane Encyclopedia, Command Tower and Arid Mesa show no rules text at all, and Wrench shows no Equip. The probe also found
something the ruling didn't: about twenty sentences that are there but **wrong or garbled**. Thunderbreak Regent's text says
"Whenever a Dragon you control enters, deal three damage to you" (the card punishes an opponent who targets your Dragon),
Wrathful Red Dragon says "deal zero damage to you", five cards say "AddCounters", five spells say only "Search.", and four
cost reducers (Pearl Medallion, Dragonspeaker Shaman, Dragonlord's Servant, Goblin Anarchomancer) print nothing. The
ruling's "no silent gaps" test would catch the blank and garbled ones but not the wrong ones; §5 proposes how to catch
those too and asks whether to fix them in this slice. The rebuild check works: I rebuilt the committed 0.3.38 engine
file from its source commit and got the same bytes (§8). Nothing here needs a Magic decision from you; §10 lists
questions for the reviewer.

## 1. Probe: what 0.3.38 prints today

Method: each relayed deck file (`compiler-decks-87975a7`, DSL stamp 0.26) wrapped as a card document and run through
`describe` at `d4d8d32`. Scratch only; the build vendors the decks for the test (§4.3).

| What | Cards (supported copies in the four decks) |
|---|---|
| No activated ability printed (the ruling's finding) | Sol Ring, Arcane Signet, Commander's Sphere, Command Tower, Hedron Archive, Arcane Encyclopedia, Mossfire Valley, Arid Mesa, The Autonomous Furnace and The Hunter Maze (the sacrifice line), Dwarven Provisioner, Thorin ({10}), Skyship Stalker (three), Sunblade Samurai (Channel), Wrench, the Treasure token; **every Equipment's Equip** |
| An enum name instead of a sentence | "AddCounters" (Cathars' Crusade, Seven-Tail Mentor, Indebted Samurai, Tarrian's Soulcleaver, Electrostatic Infantry, Gimli of the Glittering Caves); "Search." (Open the Armory, Steelshaper's Gift, Cultivate, Rampant Growth, Sylvan Tutor, Dwarven Recruiter's trigger); Wrench's granted ability `"TapTarget targetCreature"`; "When Warchanter Skald triggers" |
| A cost modifier with no sentence | Pearl Medallion, Dragonspeaker Shaman, Dragonlord's Servant, Goblin Anarchomancer, Dwarven Mauler (blank cards) |
| A sentence that says something else | Thunderbreak Regent ("enters … deal three damage to you"; is: becomes the target of an opponent's spell or ability, 3 damage to that player); Electrostatic Infantry, Erebor Flamesmith, Sram ("a permanent you control enters"; is: you cast an instant or sorcery / an Aura, Equipment or Vehicle spell); Wrathful Red Dragon ("deal zero damage to you"; is: that much damage to any target that isn't a Dragon); Gimli, Counter of Kills ("to you"; is: to that creature's controller); Thorin, Goldvein Pick, Gimli of the Glittering Caves ("deals damage"; is: combat damage to a player [or battle]); Eiganjo Exemplar ("a permanent you control attacks"; is: a Samurai or Warrior attacks alone); Dáin ("X is the number of matching permanents"); Vrondiss ("deal one damage to itself"; is: have Vrondiss deal 1 damage to itself) |
| A condition left out | Dragonmaster Outcast (if you control six or more lands), Warchanter Skald (if it's enchanted or equipped), Dwarven Mine (enters untapped) |
| Tokens never described | "create a token (described below)" on 8 cards; nothing is described below |
| Grammar | "Equipped creature get", "Konda's Hatamoto get", keywords printed with underscores ("first_strike", "double_strike", "cant_be_blocked") |

I have not checked whether each wrong sentence is only a wrong *rendering* or also a wrong *rule* in the loaded definition.
The renderer reads the definition, so most are rendering gaps (the `TriggerSentence` switch has no case for `CastSpell`,
`BecomesTarget`, `BecomesTapped` or combat-damage-to-a-player, and no `interveningIf` phrase), but the build checks each one
against the card's loaded definition first and reports any that turns out to be a rules bug separately (CLAUDE.md: report,
don't fold in).

Search requests today: `Purpose` is `"1 to hand"`, `"all to battlefieldTapped"`, `"1 to battlefieldTapped, all to hand"` or
`"found cards go on top in your order"`, and `SearchLibraryRequest` lists object ids only.

## 2. Every activated ability as a sentence (ruling §1, §3)

### 2.1 Shape
One sentence per entry of `CardDefinition.Activated`, in definition order, printed after the existing lines (a card's
lines today come in category order, not the Oracle order, which the definition doesn't keep; activated last matches the
Oracle for every deck card except lands whose mana ability Oracle prints first, and those mana lines stay where they are):

```
[From your hand — ][Equip ]<costs>: <effects>.[ <restrictions>]
```

- **Zone prefix** `From your hand — ` when `Zone == "hand"` (the only other zone the loader accepts; any future zone is a
  marker, §4.1). Ability words (Channel, 207.2c) are not in the DSL and are not invented.
- **Costs**, joined with ", ", in one fixed order (the definition keeps no cost order; this order matches every deck card's
  Oracle): mana (`ManaCost.ToString()`), `{T}`, `{Q}`, `Pay N life`, `Remove N +1/+1 counter(s) from <name>`,
  `Discard <name>` (self) or `Discard a card` / `Discard N cards`, `Sacrifice <name>`. A self reference is the card's name,
  as the ruling's example does.
- **Equip**: an entry with `Keyword == "equip"` keeps its keyword: `Equip {2}: Attach Wrench to target creature you
  control. Activate only as a sorcery.` (702.6a), with an equip quality (702.6c) as `target legendary creature you control`.
- **Restrictions**, each its own sentence after the effects: `Activate only as a sorcery.` (timing sorcery; equip prints it
  too), `Activate only once each turn.` (602.5b), `Activate only if you control <X>.` (`IfControlsDef`, `IfControlsCommander`,
  `IfCondV06` through the existing `UnlessPhrase`/`SelectorNoun` code), and a `SelfCostModifier` sentence ("This ability costs
  {N} less to activate for each …", the same phrase §4.2 adds for static cost modifiers).
- **Effects**: one new function `EffectClause(AbilityEffect, CardDefinition source)` gives each effect's clause; clauses are
  joined as Oracle joins them (", then" is not invented: two effects are two sentences unless the second is `IfYouDid`,
  which reads "If you do, …"; `Optional` prefixes "you may"). It covers every `CardEffect` the loader accepts in an
  activated position (`DslVocabulary.ActivatedSpellTargets` and the `TryAbilityEffect` cases): mana (fixed, `Choice`,
  identity, `Combinations`, `CouldProduce`, `SpendOnlyCast`/rider), draw, gain/lose life, damage, pump, grant keyword(s),
  gain control, tap, attach, search (§6's search phrase, card-text form), roll dice, counters, tokens, computed amounts ("X
  is …", the existing `ComputedAmount.Describe()`). Anything else renders the marker (§4.1). **One code path (I9):** granted
  activated abilities (`GrantedAbility.Activated`, today `a.Text`) use the same function, so Wrench reads
  `Equipped creature has "{3}, {T}: Tap target creature."`.
- Mana abilities in `Activated` (Sol Ring, Command Tower, Treasure) were never printed; the `Produces` and intrinsic lines
  are not in `Activated` (they are `ActivateManaAbility` indices over `ManaAbilitiesOf`), so nothing prints twice.

### 2.2 The five examples (ruling's list; the decks have no `{T}` pump and no hand ability with a target)

| Ability | Proposed sentence |
|---|---|
| Sunblade Samurai (Channel) | `From your hand — {2}, Discard Sunblade Samurai: Search your library for a basic Plains card, reveal it, put it into your hand, then shuffle. You gain two life.` |
| Wrench (equip; plus its other two) | `Equip {2}: Attach Wrench to target creature you control. Activate only as a sorcery.` / `{2}, Sacrifice Wrench: Draw a card.` / granted: `Equipped creature has "{3}, {T}: Tap target creature."` |
| `{T}` pump: none in the decks; nearest shapes | Skyship Stalker `{R}: Skyship Stalker gets +1/+0 until end of turn.`; Wrench's granted `{3}, {T}: Tap target creature.` ({T} with a target) |
| Sacrifice | Hedron Archive `{2}, {T}, Sacrifice Hedron Archive: Draw two cards.`; Arid Mesa `{T}, Pay 1 life, Sacrifice Arid Mesa: Search your library for a Mountain or Plains card, put it onto the battlefield, then shuffle.` |
| Hand ability with a target: none in the decks or `src/cards.json` | a test-only card (`zorvax_channeler`, `BCards`): `From your hand — {1}{R}, Discard Zorvax Channeler: Zorvax Channeler deals two damage to any target.` |

Others from the decks: `{T}: Add {C}{C}.` (Sol Ring), `{T}: Add one mana of any color in your commander's color identity.`
(Command Tower, Arcane Signet, Commander's Sphere), `{1}, {T}: Add {R}{G}.` (Mossfire Valley), `{T}, Sacrifice Treasure: Add
one mana of any color.`, `{10}: Creatures you control gain double strike until end of turn.` (Thorin), `{3}{W}: Creatures you
control get +1/+1 until end of turn.` (Dwarven Provisioner). Numbers in effects follow `Describe`'s existing style (words);
costs keep Oracle's digits ("Pay 1 life").

### 2.3 Where the sentence goes (ruling §3)
- `CardFactsView` gains `ImmutableArray<string> Abilities`: `Abilities[i]` is the sentence of `CardDefinition.Activated[i]`,
  so it lines up with `AvailableAction.AbilityIndex` for `ActivateAbility` entries (and `ManaStep`, `ManaSourceOption`,
  `AbilityTargetsRequest` of the same type). It doesn't cover `ActivateManaAbility` indices (those are the `Produces`/
  intrinsic lines, already in `Text`), nor granted abilities, which follow the printed ones at indices past
  `Activated.Count` (`EffectHooks.EffectiveActivated`, 113.10) and aren't the definition's. Q3 asks how the page names those.
- `AbilityTargetsRequest.Description` becomes `Choose the target for <name>: <sentence>` (the sentence's own final full stop
  is kept, no second one). `StackItemView`'s description of an activated ability (`StackDescription`, `PlayerApi.cs:229`,
  today `ActivatedDef.Text`) becomes the same sentence, granted ones from the granting definition (113.7a). After this,
  `ActivatedDef.Text` is read by nothing shown to a player; it stays (the loader sets it, and a removal would move nothing).

## 3. Card text: header unchanged, lines added
`Describe.Card` keeps its header and existing lines, adds §2's lines, and replaces each enum-name fallback with the marker
(§4.1). `CardFactsView.Text` is still "not promised word for word" (PLAYER_API.md §2a); the compiler's `describe` diffs move
with it (the compiler doesn't byte-pin them; the contract notes say so; I'll state the change in `COMPILER_README.md`).

## 4. No silent gaps (ruling §2)

### 4.1 The marker
Every `_ =>` fallback that prints an enum name or a placeholder (`SpellSentence`'s `{def.Effect}.`, `TriggerSentence`'s
`t.Effect.ToString()` and `When X triggers`, `GrantedText`'s raw `a.Text`, `StaticSentence`'s `Creatures`/default arms,
a token "(described below)" with nothing below) prints instead `(an ability this text doesn't describe yet)`, exactly
the ruling's words, so a gap is visible to the player and to the test, never a wrong word.

### 4.2 What the test counts
A new internal `Describe.Parts(def, db)` returns `(AbilityRef, string)` pairs; `Describe.Card` joins their strings (one
code path). `AbilityRef` is the definition's slot: keyword *i*, static *i*, replacement *i*, trigger *i*, activated *i*,
granted *i*, cost modifier *i* (`CostModifiers`, and the card's `SelfCostModifier`), enters tapped, the spell effect. The
test `CardTextCoverageTests`:
- loads the four relayed decks (§4.3) and `src/cards.json`, and for each supported definition (tokens they create
  included, through the database) builds the set of slots the definition holds and checks each has a part;
- fails on any part that contains the marker, a `CardEffect`/`TriggerEvent` enum name as a whole word, an underscore,
  "triggers,", or "(described below)", naming card, slot and text, unless the allow-list names that card and slot with a
  reason;
- the allow-list is a table in the test file, printed in the report. Expected after the build: empty for the four decks if
  Q1 is yes; otherwise the §1 rows that Q1 leaves out.
- Ablation: drop the activated parts (one flag) → the test fails naming Sol Ring's slot `activated 0`.

New cost-modifier sentences (needed for Pearl Medallion and the others to have a part): `White spells you cast cost {1}
less to cast.`, `Dragon spells you cast cost {2} less to cast.`, `Each spell you cast that's red or green costs {1} less to
cast.`, `Equip abilities you activate that target Dwarven Mauler cost {2} less to activate.`, from `CostModifierDef`'s
fields (affected selector, amount, turn, applies-to), marker for any field it can't word.

### 4.3 Which decks
`DeckGameTests` vendors `compiler-decks-cb453d1` (DSL 0.24) and pins it by `SOURCE.txt`; replacing it would move the
milestone-1 games. Proposed: vendor `relay/compiler-decks-87975a7/` byte-for-byte as `src/MtgEngine.Tests/decks-text/`
(its own `SHA256SUMS`/`SOURCE.txt`, checked in the test) for the coverage test only, and re-vendor it whenever a newer deck
relay arrives. Q2.

### 4.4 Wrong sentences (not a silent gap)
The coverage test can't tell a wrong sentence from a right one. Proposed: a golden file `src/MtgEngine.Tests/golden/
deck-card-text.txt`, the `Describe.Card` text of every supported card of the four decks, one block per card with its Oracle
text beside it (from the deck file's `text`), regenerated by a command and compared byte-for-byte by a test. The reviewer
reads its diff against the Oracle text once in this PR's review; later diffs show every change a slice makes to what a
player reads. Q1 asks whether to also fix §1's wrong and garbled sentences here.

## 5. Scope question in plain terms (Q1)
Fixing §1's wrong sentences is all in `Describe.cs` (no rules code, no log change, no DSL change): about a dozen new
phrases (cast triggers, becomes-target, becomes-tapped, combat damage to a player, attacks alone, an intervening-if
clause, "that much damage to any target that isn't a Dragon", tokens described inline: "create a Treasure token", "create a
1/1 red Dwarf creature token"), keyword names without underscores, "gets"/"has" for one creature. My recommendation is to do
it in this slice, because the user reads exactly this text when hovering and a wrong sentence is worse than a missing one;
the cost is a larger build review. The alternative is to allow-list them here and rule a "card text accuracy" slice before
the Treasure fix or after it.

## 6. Searches name the cards and say what is sought (ruling §4)

### 6.1 Fields
- `SearchLibraryRequest.CardDefinitions`: the definition id of each card in `Cards`, same order. `ArrangeLibraryTopRequest`
  and `AssignFoundCardsRequest` gain the same field for their `Cards`.
- `CardFacts`: `RequestDefinitions` already returns the definitions behind `sl.Cards`/`al.Cards`/`af.Cards`, so the searcher
  can already ask `CardFacts` for every library card's definition during its search. And a library holds only its owner's
  cards (400.3, `library` accepts `you` only, O-21), all of them in the searcher's own decklist, which `CardFacts` answers
  for at any time. So the new information is the **mapping** id → definition, not the facts. Q4 asks how the ruling's
  "CardFacts … never before or after" test should read given that.

### 6.2 The log (Q5)
The request is logged: `DecisionLoggedEvent(Seq, Request, Response)`. Two consequences the ruling's "nothing in the log
changes" doesn't cover:
1. A new serialized field writes the whole library's definition list into every logged search (≈100 strings per
   search). Proposed: `CardDefinitions` is a never-serialized init property, the `AvailableAction.Payable` pattern (0.3.32):
   the log's bytes don't move for it, and a request read back from a log has it empty (documented).
2. `Purpose` and `AbilityTargetsRequest.Description` are positional, serialized strings: changing their wording changes the
   log text of every game with a search or a targeted activation, so the fuzz digest moves (golden logs don't: none of
   `golden/` holds either request kind, checked). Proposed: accept it and prove it is text only, with a test-only switch
   that renders the 0.3.38 strings and reproduces the 0.3.38 digest (the batch 1–3 `exclude-*` pattern). Alternative: keep
   both strings as they are in the log and add never-serialized `Sentence` properties beside them; the page reads those.

### 6.3 `Purpose` as a sentence
Built from the `SearchSpec` alone (not from what the library holds), with one search phrase shared with the card text
(§2.1, I9): the card-text form is Oracle's ("Search your library for …"), the request form speaks to the searcher
("Find …"). Parts: quantity (`Max == 1`: "up to one" / "a" when `Min == 1`; `Max < 0`: "any number of"; else "up to N"),
noun (`SelectorNoun` extended to `AnySubtypes`, `AnyTypes`, `Name`, colours and `of: card` → "card"; marker for any field
it can't word, and the coverage test runs over every deck search spec too), reveal, destinations in slot order, the INT-10
short fill, shuffle placement, and 701.23d.

| Search (deck) | `Purpose` |
|---|---|
| Sunblade Samurai, Channel | Find up to one basic Plains card. Reveal it and put it into your hand, then shuffle. |
| Arid Mesa | Find up to one Mountain or Plains card. Put it onto the battlefield, then shuffle. |
| Open the Armory | Find up to one Aura or Equipment card. Reveal it and put it into your hand, then shuffle. |
| Steelshaper's Gift | Find up to one Equipment card. Reveal it and put it into your hand, then shuffle. |
| Rampant Growth | Find up to one basic land card. Put it onto the battlefield tapped, then shuffle. |
| Cultivate | Find up to two basic land cards. Reveal them, put one onto the battlefield tapped and the other into your hand, then shuffle. If you find only one, it goes onto the battlefield tapped. |
| Sylvan Tutor | Find up to one creature card. Reveal it, then shuffle and put it on top of your library. |
| Dwarven Recruiter (trigger) | Find any number of Dwarf cards. Reveal them, then shuffle and put them on top of your library in the order you choose. |
| Forced find (no stated quality, 701.23d; test card, none in the decks) | Find a card. You must find one if your library has any. Put it into your hand, then shuffle. |

Every "up to" row may find none (701.23b); the sentence says so through "up to", as Oracle does. The answer still names
object ids.

## 7. Hidden information (ruling §5, P2 on the engine side)
Extensions of `PlayerSurfaceTests`' non-interference tests:
1. Seat 0 searches; swapping seat 0's library order and contents (same decklist) changes nothing seat 1–3 receive (view,
   pending request, `CardFacts` answers for every definition), compared as JSON.
2. Seat 0's `Pending()` carries `CardDefinitions` only while its own search, arrange or assign request is pending; before
   the cast and after the answer, no request or view of seat 0 maps a library id to a definition (scan every view and
   request for library ids; the existing `VisibleTo` rule).
3. Seats 1–3 never receive a `SearchLibraryRequest`/`ArrangeLibraryTopRequest`/`AssignFoundCardsRequest` of seat 0 (already
   true: `PendingFor` filters by seat; pinned again with the new field).
4. Ablation: a test-only flag that also fills `CardDefinitions` on the seat's priority request (or sends seat 0's search to
   seat 1) makes test 1 or 2 fail; one line in the report.

## 8. Release check and workflow pins (ruling's second part; its own commit after the code commits)

### 8.1 Probe (done)
| Build | `MtgEngine.dll` sha256 |
|---|---|
| committed `dist/engine-player-0.3.38` (built from `f3b57a1`) | `4166f3e6…6f7d` |
| rebuilt from `f3b57a1`, SDK 10.0.116, Linux, folder `/tmp/rb/f3` | `4166f3e6…6f7d` (identical; `deps.json`, the check-card `MtgEngine.Tests.dll`, `.deps.json`, `.runtimeconfig.json` identical too) |
| `d4d8d32` built from two different folders | `0852b771…3d78` both (paths don't leak with `DebugType=none`) |
| relayed `engine-player-0.3.37` (built from `09c4d64`) | `606890c1…84c5` |
| rebuilt from a **git checkout** of `09c4d64` | `689acd45…9061` (differs) |
| rebuilt from `git archive 09c4d64` (no `.git`), or from the checkout with `-p:IncludeSourceRevisionInInformationalVersion=false` | `606890c1…84c5` (identical) |

So the only build input besides the tree and the SDK is the commit hash the SDK writes into
`AssemblyInformationalVersion` (`1.0.0+<sha>`) when it builds inside a git checkout: 0.3.37 was built from a tree without
`.git`, 0.3.38 inside one. Proposed fix in the project (ruling 8.1's "fix it in the project"): set
`IncludeSourceRevisionInInformationalVersion=false` in both csproj files (with `Deterministic`, already the default, stated
explicitly), so the bytes depend on the code tree and the SDK only, and `BUILD.txt` carries the commit. Q6.

### 8.2 `BUILD.txt` and the `dist-check` job
`BUILD.txt` (in each new dist folder, listed in its `SHA256SUMS`), three lines: `commit <40-hex>`, `sdk 10.0.116`,
`command dotnet publish src/MtgEngine -c Release -p:DebugType=none -o <out>` (check-card: `src/MtgEngine.Tests -c Release
-p:UseAppHost=false -p:DebugType=none`). The job (`ci.yml`, Linux): checkout with `fetch-depth: 0`; find the newest
`dist/engine-*-<version>/` folders by version; read `BUILD.txt`; `git worktree add` that commit; `setup-dotnet` with that
exact SDK; run the command into a scratch folder; for every file in `SHA256SUMS` that the publish produced, `cmp` against
the committed file; `PLAYER_API.md` against `docs/PLAYER_API.md` at that commit; `README.md`/`BUILD.txt` by sum only (no
source). Any mismatch or missing file fails the job. Ablation: one flipped byte in a committed DLL on a scratch branch
(never merged, never pushed to `main`), its failing run linked in the report.

### 8.3 Pins
Every `uses:` in `ci.yml` and `docs-lint.yml` (`actions/checkout@v4`, `actions/setup-dotnet@v4`, `actions/upload-artifact@v4`,
`actions/setup-python@v5`) to the full commit SHA of the exact release tag it points at on the build day, tag as a comment,
`permissions: contents: read` at the top of both. This session's GitHub access is scoped to the four project repositories,
so I can't read `actions/*` to resolve the tags. Q7.

## 9. Tests, fuzz and the digest
- `CardTextTests`: Sunblade Samurai's `Text` and `CardFacts(...).Abilities[0]` (exact strings of §2.2); Wrench's three;
  Sol Ring and Command Tower; the hand-target test card; an `AbilityTargetsRequest.Description` and a stack item's
  description for Wrench's granted tap ability.
- `CardTextCoverageTests` (§4.2) and the golden text test (§4.4).
- `SearchNamesTests`: Sunblade Samurai's Channel in a game (`CardDefinitions` equals the library's definitions in order,
  `Purpose` as §6.3, finding none is accepted); a forced find (701.23d: zero found is refused, one accepted); Cultivate's
  assign request carries its two definitions; Dwarven Recruiter's arrange request carries its found cards'. Each scenario
  calls `FuzzTests.ValidateState` and checks replay from the log.
- §7's P2 tests. No 616.1 change, so no both-orders test.
- Ablations, one line each: activated parts off (coverage), `CardDefinitions` leak (P2), the 0.3.38-strings switch (digest
  reproduced), and the `dist-check` byte flip (link).
- Fuzz: no new cards, no new random draws; the digest moves only through §6.2's strings, shown by the switch.

## 10. Questions for the reviewer
- **Q1** (§5): fix the wrong and garbled sentences of §1 in this slice (recommended), or allow-list them for a later slice?
- **Q2** (§4.3): vendor `compiler-decks-87975a7` as a second test folder `decks-text/` for the coverage and golden tests,
  leaving `DeckGameTests` on `cb453d1`?
- **Q3** (§2.3): granted abilities are not in `CardFacts.Abilities`. Proposed: `AvailableAction` gains a never-serialized
  `Description` (the sentence, granted ones included) for `ActivateAbility` entries, so a menu needs no lookup. Or leave
  granted ones to a later minor.
- **Q4** (§6.1): the searcher's library cards are all in its own decklist, which `CardFacts` answers for at any time. Read
  §5's "CardFacts … only during its own search" as "the id → definition mapping (`CardDefinitions`) only during its own
  search, and `CardFacts` never answers for a definition outside the seat's known set"?
- **Q5** (§6.2): `CardDefinitions` never serialized; `Purpose` and `Description` change in the log with the digest proof
  (recommended), or keep the logged strings and add never-serialized sentence properties?
- **Q6** (§8.1): turn off the source revision in the informational version (bytes depend on tree + SDK), or keep it and
  have `dist-check` require a git checkout of the exact commit?
- **Q7** (§8.3): may the build read the four `actions/*` repositories' tags (`git ls-remote`), or will the review ruling
  give the four SHAs?

## 11. IDs reserved
D74: the search request carries the library's definitions to the searcher, never serialized; activated sentences come
from one effect-clause function shared with granted abilities. No INT entry expected (ability words are 207.2c, CR text);
the new open items, if any, take the next O-numbers in `HANDOFF.md`.
