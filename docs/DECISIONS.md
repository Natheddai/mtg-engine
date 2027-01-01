# Decisions (append-only; newest last)

Record every architectural choice with its reason. Never rewrite entries —
supersede with a new dated entry.

## ID index (added 2026-11-26, session-start overhaul v2.3)
Index only — an entry's own text below is unchanged; cite decisions by ID
(e.g. "DECISIONS D34") going forward. Order matches the file (oldest first).

| ID | Tag | Decision |
|---|---|---|
| D1 | 0.2.0 | Engine first, card DSL after Phase 2 |
| D2 | 0.2.1 | Capabilities generated from dispatch tables |
| D3 | 0.2.4–0.2.5 | End-step-only delayed triggers in Phase 2 |
| D4 | 0.2.6–0.2.8 | One zone-change shape; quiescent-compat retirement |
| D5 | 0.2.9 | pump→modifyPT rename-with-compat |
| D6 | 0.2.10 | 616.1 interactive ordering as propose/commit |
| D7 | 0.2.10 | Menace M1 simplification |
| D8 | 0.2.12 | Spell-position shields are controller-anchored |
| D9 | 0.2.14 | The 0.2→0.3 schema split rather than silent absorption |
| D10 | guardrails 3a | No-behavior guardrails before further slices |
| D11 | 0.2.15 | Combat-only damage scope as an enum-valued field |
| D12 | 0.2.16 | Cross-kind instead as a fixed pairing table |
| D13 | 0.2.16, build shapes | Both build shapes are required gates |
| D14 | 0.2.17 | I19 pinned structurally as well as behaviourally |
| D15 | 0.2.17 guardrails | The zip-era browser Roslyn harness is retired as a gate |
| D16 | 0.2.17 guardrails | The fuzz gate runs seeds 0–999 |
| D17 | 0.2.18 | DSL version acceptance is a table, not a range |
| D18 | 0.2.18 docs + I1 | Browser-harness retirement confirmed; files deleted |
| D19 | 0.2.18, I9 | Enum-valued fields are type-checked once, up front |
| D20 | 0.2.18, I14 | I14 reworded: format data is data, not per-card code |
| D21 | 0.2.18, gates | Gate 2 (single-assembly) is build-only |
| D22 | 0.2.19, manifest limits | Every capabilities key is now a table |
| D23 | CR pin | RulesVersion moved from 2025-11-07 to 2026-06-19 |
| D24 | v0.6 design, approximation, **retired by D98** | Aura host choice before 616.1 ordering |
| D25 | SBA approximation | RunOneSBA performs one action per pass |
| D26 | 0.3.0 slice A1 | v0.6 acceptance is table-driven |
| D27 | 0.3.0 slice A2 | Selectors is the only place selector semantics live |
| D28 | CR pin 2026-11-06 | RulesVersion moved to 2026-11-06 |
| D29 | 0.3.1 slice B1 | Activation makes every choice first, then commits in one run |
| D30 | citations | The 13 wrong citations are fixed |
| D31 | 0.3.2 slice B2 | Schema v0.7 cut; effect lists, resolution-created entries, derived mana abilities |
| D32 | ruling 9be8fc7 §2, INT-1 | 616.1 order choice inside an SBA loop is not optional |
| D33 | 0.3.3 | Contract fixes |
| D34 | 0.3.4, D1 Part A | SBA loop: fixed point by state equality |
| D35 | 0.3.4, D1 Part B | Layers 2 and 4: one battlefield-wide pass |
| D36 | 0.3.4, D1 Part C | 704.3: one check is one event |
| D37 | 0.3.5, slice AE | Attachment is state on the attachment |
| D38 | 0.3.7, slice E1 | One event is one trigger group |
| D39 | 0.3.8, slice E2 | Attack and combat-damage triggers through the same groups |
| D40 | 0.3.9 | Stored-controller sweep; I23 |
| D41 | 0.3.10, slice C1 | Entry replacements are synthesised self entries; tokens ignore them (token part superseded by D71, 0.3.38: a token applies its own self entries, printed or copied) |
| D42 | 0.3.10, slice C1 | Self entries after a redirect, and 614.12's view: two approximations |
| D43 | 0.3.11, slice D1 | Commander identity from definition data; a second commander rides GameCreatedEvent |
| D44 | 0.3.11, slice D2 | Predefined tokens are loader-parsed DSL data; `requiredUnless`; artifact tokens |
| D45 | 0.3.12, slice E1 | Tokens cease by a logged SBA (704.5d); 111.8 a declared approximation |
| D46 | 0.3.13, slice F | Adventurer cards: second definition, stack flag, exile tail, play permissions |
| D47 | 0.3.13, slice F | A copy of an Adventure spell ceases without being exiled (I17 shortcut) |
| D48 | 0.3.14, slice G | Per-value schema gates (`valuesSince`); object damage sets stage their remaining objects; trigger mana color rides the trigger |
| D49 | 0.3.15, slice H1 | Intrinsic land mana is derived from layer-4 output; spelled-out copies fold on load; mana actions carry an ability index |
| D50 | 0.3.16, slice I | Library search: resolution-time decisions staged in `PendingSearch`, moves as one group with a data tail, arrangement inside one shuffle event |
| D52 | 0.3.19, slice J Part B | A player leaves at any waiting point: staged work continues per field (INT-11), kept requests re-raised, the turn continues (800.4j); declared approximations |
| D51 | 0.3.18, slice J Part A | Simultaneous entry: a move list carries its batch of entrant ids; replacements are evaluated on a before-batch view; entrants' enters triggers queue after the list |
| D54 | 0.3.22, cost modifiers part 2 | Counted cost amounts read at lock-in; activated-ability modifiers read the source, the keyword and the targets (target before price, per-target affordability); printed colours from the mana cost or the colour indicator |
| D55 | 0.3.23, command zone part A | Commanders are card objects keyed at setup (command-zone mode beside name mode); the tax in `Costs`; 704.6d asked before the check acts, a decline is a fact; commander damage stated on the event |
| D56 | 0.3.24, command zone part B | 903.9b: a rules-made replacement candidate; the replacement pass can stop to ask the owner and commits nothing; answers are staged inputs re-run at resume; draws, re-offers and index 62 |
| D57 | 0.3.25, computed amounts | One amount reader (`Amounts`) for effect amounts and counted cost amounts; read once when the effect is applied, every remainder carries the number; LKI from the logged move; v0.18 gates the verdicts |
| D58 | 0.3.26, commander trigger events | One ability, several trigger events (`TriggerDef.OrOn`, one detection site per event, at most once per occurrence); triggered pump runs the activated pump path; bushido is a keyword expansion; v0.19 gates the verdicts (`effectsSince`) |
| D59 | 0.3.27, tokens from triggers | A token with abilities is a v0.6 card object parsed by the v0.6 loader (one ability vocabulary); triggered createToken/sacrifice ride the queued trigger; `effectsImplementedSince` keeps old causes |
| D60 | 0.3.28, triggered targets | A triggered ability's target is chosen at placement (after APNAP order) as a paused `AbilityTargetsRequest` naming the trigger, re-staged from state; a forced choice is not asked; no legal target removes it; 608.2b on resolution against its own selector; `stats` evaluated; `triggerTarget` in the manifest |
| D61 | 0.3.29, "you may" | One `OptionalEffectRequest`/`Response` for every optional effect, asked as the effect is reached on resolution (state frozen; a "no" is a logged decision); effect flags `optional`/`ifYouDid` (each `ifYouDid` needs an earlier `optional`); triggered abilities keep one effect; declared approximation: asked even when the effect would do nothing |
| D62 | 0.3.30, rolling dice | A roll is one logged `DiceRolledEvent` (results + new RNG state, I8); "one or more dice" triggers once per instruction; a triggered roll rides the stack item's `Pump` slot as an `AbilityEffect`; version-gated shapes via `TriggerShapesSince`. |
| D63 | 0.3.31, prevention by origin | Whether a prevention wears out depends on where it came from: a resolved spell's entry (explicit controller) is a 615.7 shield, a permanent's is per event (615.10), "all" is never counted; the `turn` gate lives on the replacement entry and is read through the derived controller at the event. |
| D64 | 0.3.32, the player surface | Hidden information is enforced at the surface, not in state: a player program holds a `PlayerSeat` (its view, its request, a submit for its seat only, card facts it may know); views and `Payable`/`Affordable`/`ManaPlan` are computed on demand, never stored or logged; a rejection naming an id the seat may not see is one generic message; `State` and the test hooks are internal; the log text uses `\n` everywhere. |
| D65 | 0.3.33, multi-type cards | A card is the set of its printed types (300.2): `CardKind` is removed, `CardDefinition.Types` is the one source, the `Is*` predicates mean "has this printed type" and every in-game check reads the derived view; the implemented sets are one table (`DslVocabulary.TypeSetProblem`, manifest `v06.cardTypeSets`) |
| D66 | 0.3.33, .NET 10 (no version cut) | The engine, its tests and the single-assembly gate target `net10.0` (LTS); .NET 8 is out of support. Behaviour, logs and the manifest are unchanged; frozen `dist/` folders keep their .NET 8 builds |
| D67 | 0.3.41, combat preview | `PreviewCombat`/`PreviewBlocks` run on a sandbox `GameEngine` (redacted state, log copy, fixed random stream, staging must be clear) that never changes the real game (I24); defaults are the first option listed and named in `Choices`; hidden or random reads, unanswered requests and budget stops are `Flags`, never exceptions; menace minimums generalised to every "N or more" rule (802.4b-style, retires D7) |
| D68 | 0.3.34, mana abilities while paying | Targets are chosen before paying (601.2c) and a short pool is topped up by the payer's {T}-only mana sources at 601.2g (`ManaSourcesRequest`, staged, committed first); an activation offers the targets those sources can pay for (declared approximation until cancel exists); other mana abilities stay "float first" (D67 is reserved for the combat preview) |
| D69 | 0.3.36, card batch 1 (Equipment and keyword grants) | Protection, shroud, landwalk and granted ward are keywords (canonical `protection:<C>`, `landwalk:<selector>`, `ward:<mana>`), so layer 6 grants and "loses all abilities" handle them; every target path asks one `WhyUntargetable`, blocking one `WhyCantBlock`; a granted ability lives on its source's definition and reaches the host by a layer-6 entry; static `while` conditions read "you" as the source's controller (109.5) |
| D70 | 0.3.37, card batch 2 (triggers, counters, conditions) | Cast, tapped and target triggers are detected from the logged event in `Append` (never in replay); "that player" / "that much" / the trigger object are stamped on the queued trigger (I7); a triggered chosen target of any controller (players too) goes through one legality path (`TriggerTargetLegal`) with ward paid from the pool at placement; hone counters are a rule of the counter read in `LayeredPT`; a v0.6 intervening-if rides whole and is read at trigger, placement and resolution; new keyword values carry `keywordsSince` |
| D71 | 0.3.38, card batch 3 (entry choices, other-scope entries) | Every choice made as a permanent enters (reveal, copy, creature type, colour) is one `EntryChoiceRequest` asked inside the replacement pass (D56's Ask/stage/re-run path, I18); a copy entry applies first (616.1c) and the self entries are then recomputed from the copied definition (616.1f, O-26 closed for entries); a token applies its own self entries, printed or copied (D41's token exclusion lifted, O-16 closed); other-scope entries are stored entries decided on the object as it would exist on the battlefield and apply to tokens; a chosen value is stored on the object and bound into a selector before evaluation (I21) |
| D72 | 0.3.38, card batch 3 (tagged mana, hybrid) | The pool keeps restricted and rider mana as tagged piles naming their source ability (106.4, 106.6); a payment names piles or takes the default order (legal restricted, matching rider, untagged, other rider) and the result is logged (I8); hybrid symbols are pairs of halves, mana value the larger (202.3f), paid as the payer names or the first payable half, logged; unknown mana symbols are a named `Unimplemented`; the manifest's top-level `triggerShapes` stays derived from the loader's table (I12) |
| D73 | 0.3.38, card batch 3 (faces, transform, Path of Mettle pieces) | A transforming double-faced card is two linked definitions (D46's pattern); `Transformed` on the object picks the printed definition the view starts from (I10); `TransformedEvent` flips it and 701.27g is a stamp on the stack item; "attacked this turn" is `GameObject.AttackedTurn`, which moves the full hash of the 0.2.19 golden logs, so gate 3 zeroes that one field; a random choice draws the engine's seeded stream (I8); `eachCreatureOpponentsControl` is an alias of its selector in every position |
| D74 | 0.3.39, card text and search names | Sentences shown to a player (`AvailableAction.Sentence`, `AbilityTargetsRequest.Sentence`, `SearchLibraryRequest.Sentence`, `CardFactsView.Abilities`) and a searcher's card names (`CardDefinitions`) are `[JsonIgnore]` init properties built from the definitions by `Describe` (one phrase table, I9), never serialized; `Purpose` and every `Description` keep their 0.3.38 bytes as log text, so logs, golden logs and the fuzz digest do not move; release folders carry `BUILD.txt` and a CI job rebuilds the newest from its commit |
| D75 | 0.3.40, Treasure, refusal and cancel | A mana ability whose costs are {T} and/or sacrificing its source is a planned and offered source, sacrificed last (narrows D68 (3)); a cast or activation that the pool plus those sources can't pay is refused at its start (a cast with a target-dependent reduction: at its chosen target) with one message, never left on a payment request it can't pay; every request of a staged, uncommitted cast or activation is `Cancelable` and `CancelResponse` drops it as a declared digital-play choice (734.1 with nothing to reverse); the flags are `[JsonIgnore]`; the fuzz digest moves, proven by the `restore-0.3.39` switch |
| D76 | 0.3.42, card batch 4 (damage stages) | Damage has an amount stage (prevention, `addDamage`, redirect: they meet in the 616.1 order the affected player chooses, re-checked and re-asked after each applied effect) and a result stage (`lifeFloor`, Worship: never in an order request); "the next time" covers one simultaneous dealing; source choices leave out "referred to by" objects; Worship below 1 leaves life unchanged; narrows O-26 to non-damage events |
| D77 | 0.3.42, card batch 4 (attack costs, Phyrexian) | Attack costs are a staged, cancelable `AttackCostRequest` after attackers are declared (508.1h); Phyrexian symbols are a hybrid half paid with mana or 2 life (`HybridAs` "P"); the sandbox and the random agent pay mana when the pool can, a seat always chooses; narrows O-45 to hybrid Phyrexian |
| D78 | 0.3.42, card batch 4 (combat and cast rules) | Extra combat phases are counted in state by `ExtraPhaseAddedEvent`; block requirements are obeyed to the maximum by a bounded search whose path is logged; cast prohibitions are rule statics checked when a cast is offered and when it starts; myriad tokens are an `AttackerAddedEvent` with declared approximations |
| D79 | 0.3.44, E5a (616.1f for draws, life, moves) | Draws, life changes and moves that are not entries go through D76's step loop (one application at a time, re-checked, re-asked over a new set, 616.2); entries, 903.9b events and moves a replacement could send onto the battlefield keep their pass; closes O-26 |
| D80 | 0.3.45, E5b part 1 (static computed amounts) | A `modifyPT` static may carry an amount evaluated in layer 7c on every read (never cached); `keywordValue` sums every bushido instance (declared approximation, Takeno); a static may affect a filtered group of permanents |
| D81 | 0.3.46, E5b part 2 (effect lists) | A spell's or triggered ability's list of up to 2 effects runs through the one effect runner (as activated lists do); `ifYouDidNot`; "its controller" is the target's last-known controller; an optional action that can't be done when reached counts as not done |
| D82 | 0.3.47, E6a part 1 (destroy any permanent type) | `destroy` is one effect for every permanent type: the type is the chosen target's selector word (`targetPermanent`, `targetArtifact`, `targetEnchantment`, v0.31), read by the same target legality as `targetCreature`; the spell, activated and triggered paths share the one resolution; the words are version-gated by `targetWordsSince` (checker, loader and manifest oracle) |
| D83 | 0.3.48, E6a part 2 (discard as a cost and an effect) | A spell's discard cost is chosen after targets and paid first, before mana, through the routed move (it can pause, 616.1), and an unpayable one is refused; effect choices (an effect's discard, choosing permanents without targeting) share one staging field `_effectChoice`; a trigger may move only a chosen permanent; activations offer every legal target and refuse an unaffordable one at its choice (O-50) |
| D84 | 0.3.49, E6a part 3 (zone returns, blinks, linked exile) | A zone return is one routed move of a new object (400.7); "until this leaves" and "at the next end step" are an exile link built from events (`ExileLinkCreated`/`Ended`), read by one watcher in the main loop or by a delayed trigger; tokens and moved cards never return; any number of targets reuses selector `quantity` |
| D85 | 0.3.50, E6a part 4 (scry) | Scry is one decision (`ScryRequest`, staged in `_effectChoice`, to the scrying seat only) and one non-zone-change library event (`LibraryScriedEvent`: top and bottom lists); scry 0 is nothing, an empty library still scries; a blink's exile of several targets is one trigger group, and links ended at one pass return in one batch (610.3d) |
| D86 | 0.3.51, E6b (dice results tables, spell effects until end of turn) | A results table's chosen row is spliced into the running effect list right after the roll (one tail, so a pause in the row resumes it, I18); "the result" is read from the logged roll; spell lists create until-end-of-turn effects on a target, the trigger object or a locked group through one helper; an effect may carry its own `if` |
| D87 | 0.3.53, E7a (triggers and abilities that do one more thing) | A triggered ability has one chosen target (`TargetSpec`), and every listed effect that names it reads that target through the one effect runner (list word `target`); an attach may name the trigger object as host or as attachment; "its controller may search" is asked of, and shown to, the target's last-known controller only |
| D88 | 0.3.54, E7b (the chosen type, counters and counted bonuses) | A chosen type is bound from the ability's own source at every read (607.2d); a counter without a rule of its own is a name and a number in one store on the object, and names that have rules are refused until built; counted bonuses are static amounts read live in layer 7c; "lose [keywords]" is one layer-6 removal per keyword on a group fixed at resolution; "cast or copy" is a flag on the cast trigger |
| D89 | 0.3.55, E8a (storied, enchanted-or-equipped, permissions) | The enduring story is a flag on the player set by a logged event right after the event or group that earns it, before that event's triggers; gates and groups of statics reuse the existing readers; a dies trigger finds its card only in the graveyard it went to; sacrifice N is chosen one at a time and paid as one event; flash, land and extra-trigger permissions have one reader each; an extra trigger instance is queued and logged like the first |
| D90 | 0.3.56, E8b (look at the top cards, pay on resolution, choose a colour) | Every question asked inside an effect is staged as one pending effect choice with the rest of the list as its tail and read again from live state at the answer; a payment commits nothing before its last answer; a chosen word is bound into the run, never stored on the source; the random bottom order is a logged fact, not a shuffle; "when you do" is one queued reflexive trigger, never doubled |
| D91 | 0.3.57, E9a (equip and casting costs) | One staged question picks one way to pay ({0} or printed) before targets, and only the base cost changes; "first equip each turn" is a count on the player folded from the activation event; "triggers only once each turn" caps the number after additional triggers |
| D92 | 0.3.58, E9b (triggers, targets and mass effects) | What "this way" and "when you do" refer to is read from the log of this ability's own events, never from what was matched; a target chosen for one player is stored with that player and rechecked against them; a comparison with the source's power becomes a number before the selector is matched; proliferate is one action over counts read first |
| D93 | 0.3.59, E10 (mana, dice and counted amounts) | An effect list that no general rule covers is a listed pattern, judged and lowered whole; "that much" and "it" are accepted only on events that supply them, any other use is refused by name; kept mana is a pile with a flag the end of a step reads; exert is a set of players on the permanent, cleared by that player's untap step; planning counts but never rolls |
| D94 | 0.3.60, ward as a triggered ability | Ward (702.21a) triggers once per instance, stamped with its cost, the payer and the stack id it counters; "[effect] unless that player pays" (118.12a) is one runner that asks that player as it resolves; replaces the ward parts of D29, D69, D70 and D92 |
| D95 | 0.3.61, modes and gift | A card with modes or a gift is checked and parsed once per mode, as the ordinary card it is with that mode alone; what was chosen (modes, each mode's targets, the promised opponent) is one record on the stack item that a copy takes along; targets are judged by their own mode and the spell does nothing only when all of them are illegal; "you and creatures you control" and "all creatures able to block" are read when they matter, never fixed on resolution |
| D96 | 0.3.62, {X} costs | X is asked after modes, the way to pay and the gift, before targets; it is kept in the record of choices on the stack item (a copy takes it along) and in the mana ability's event; `Costs.AtX` is the only place {X} becomes generic mana, before increases and reductions; the greatest X offered is what the ordinary "can it be paid" check accepts; an X on a card without {X} in the same cost is refused by name |
| D97 | 0.3.63, convoke, mana riders with effects | A permanent tapped for convoke lowers what is left of the locked total and is one more unit in the one affordability check; it rides on the payment tail and is tapped after the mana abilities, after a last look that takes the cast back if it can't be paid; a rider with effects is queued once per spent mana as a delayed trigger when the spell is cast |
| D98 | 0.3.64, Auras | An Aura's host rides on the move that puts it onto the battlefield; one legality test for the cast, the entry and 704.5m; an Aura that enters without being cast asks its controller as the last step of the replacement pass, and with nothing to enchant the move does not happen |
| D101 | 0.3.67, ways to pay for a spell | One list of ways to cast a card drives the offer, the check, the price and the question; an overloaded spell is the printed one read a second time with "each" for "target", never written in the card file; flashback's exile is part of the one move by which a spell leaves the stack; a suggested payment takes the least life that works |
| D102 | 0.3.68, what an ordering question says, mana in any combination of colours | Each trigger or replacement effect in an ordering question carries its source, its text and its cause, or "a hidden card"; one question decides all the mana of "any combination of colors"; restricted mana names what it pays for, spells or abilities; "remove X counters" is an X like any other |
| D103 | 0.3.69, paying {X} as an ability resolves, Equipment for some creatures, counters counted on entry | X is chosen after the "you may" and then paid like any payment; "can be attached only to" is asked where every equip host is checked, not at targeting; "shares with equipped creature" becomes an ordinary colour or type filter as layer 7c reads it; a number that counts the chosen type always comes after the choice |
| D104 | 0.3.70, token copies made by an ability, beginning of combat, no legend rule for some permanents | one method makes every token copy; "isn't legendary" is part of the copy, haste and the sacrifice belong to that one token; a copy that has left is remembered as what it was |
| D105 | 0.3.71, goad and attack requirements, "isn't blocked", "assigns no combat damage", "when you do" after a token | goad is a mark on the permanent, not an ability; one function says whom a creature must attack, for the request and the check; paying is never required |
| D106 | 0.3.72, changeling, riot, "can't be countered", an ability and a creature type gained for good | changeling is one mark that only one helper reads; riot is an entry replacement and its haste belongs to the new object; a counterspell still resolves; a lasting effect goes with its creature |
| D107 | 0.3.73, planeswalkers, the rule: loyalty, attacks on them, damage to them, leaving combat | the damage event states the loyalty lost, so the applier needs no layers; one method says what an attacker is attacking now, and the defending player never changes; an unattackable or illegal answer is refused, never thrown |
| D108 | 0.3.74, the first planeswalker cards: "up to one target", exile until its owner's end step, one kept for each player, each player may choose, an attack limit | whole shapes, judged as written; staged choices worked out afresh from the answers so far and the state now; the attack limit is counted on the declaration, and goaded creatures share the free places |
| D109 | 0.3.75, Class levels, ignored dice, beneath the top X cards, "exile this" as a cost | a level is a mark on the permanent, and each ability under a bar carries the least level it exists from; an ignored roll is recorded and counts nowhere; "beneath the top X" is part of the one move |
| D110 | 0.3.76, casting from the top of the library, hideaway | one method each says who sees a library's top card and a face-down exiled card, and everything a seat gets asks it; the next card is unseen while a cost is paid; whoever controls the permanent gains the look and keeps it |
| D111 | 0.3.77, what a leaving player still controlled | exiled by ordinary moves straight after the player left, and at every later pass of the main loop when a control effect ends |
| D112 | 0.3.77, the monarch | one event sets it; its two triggers have a rules-made definition and no source object; the equip ability's own reduction is a gate on its cost |
| D113 | 0.3.77, finality counters, casts from your graveyard by a static | the exile is a replacement made up for the move from the live counter; the permission is asked as the cast begins, and the counter travels with the spell |
| D115 | 0.3.78, slow big boards | What the layer module works out in one state is kept beside that state, for its own objects only, and never carried to the next one; an effect knows its layer from the moment it is made |
| D116 | 0.3.79, copies on the stack | A copy of an ability is its own event, not a trigger or an activation; new targets are one event with the whole final set, judged for the controller of what they are for; a copy of an Aura spell becomes a token without being "created" |
| D117 | 0.3.80, attack duties | An own "attacks each combat if able" is one more requirement beside goad; whom a creature can't attack is one mark on it that names its combat; restrictions are taken out before requirements are counted |
| D118 | 0.3.81, Sagas | A chapter is a trigger with a number, found where lore counters are put; the number travels to the stack, so 704.5s asks the stack and the queue; an attack tax from an effect is kept with the player |
| D120 | 0.3.86, numbers held | Game numbers are exact up to one billion either way and held there, at every step: one module (`Numbers`) adds and multiplies them in 64 bits; a departure from the CR, which has no maximum |
| D119 | 0.3.82, prepared | The mark on the permanent is the id of the copy in exile, so the two can't disagree; the cast is the ordinary cast from exile; unprepared is its own event, right after the cast |
| D121 | 0.3.87, player-facing facts | Everything a player reads is worked out from the log and the state when it is asked for; internal trigger names stay in the log; public choices are a list of named kinds, so a new kind is hidden until it is added |
| D114 | 0.3.77, sneak | a way to pay with its own timing; the returned creature is a cost, and what it attacked is noted before it leaves |
| D100 | 0.3.66, casting while resolving | A cast made during a resolution carries the staged run: a cancel goes back to its question, and the rest of the list rides the cast's own tails; one helper says what can be cast, for the offer and the answer; a gone source's colours are kept in its last known information; identical hybrid symbols are listed once per count |
| D99 | 0.3.65, play from exile | One permission store and one helper for the offer, the cast and the land play; when a permission ends is decided at each cleanup or end step, never worked out ahead; "those cards" travel in a link of their own; a chosen word filters which abilities exist |
| D53 | 0.3.21, cost modifiers part 1 | One cost module (`Costs.cs`, I11 extension); totals locked into the staging at the payment request; a spell's colours from its mana cost |

- 2026-11 (0.2.0) — Engine first, card DSL after Phase 2. The deterministic core
  (combat, keywords, triggers, immutable log + replay) stabilized before any
  card-DSL text existed, so the DSL maps onto proven semantics rather than
  inventing them.
- 2026-11 (0.2.1) — Capabilities generated from dispatch tables. The manifest
  serializes the loader's own vocabulary tables, so it cannot drift from the
  interpreter (drift caught once: missing effect targets; the generator now
  prevents recurrence).
- 2026-11 (0.2.4–0.2.5) — End-step-only delayed triggers in Phase 2; upkeep
  delay and full layer engine arrive as their own slices (0.2.4 durations,
  0.2.5 layers). Small, separately-verified batches over one large one.
- 2026-11 (0.2.6–0.2.8) — One zone-change shape (`ObjectMovedZoneEvent` with
  new identity + last-known info); quiescent-compat retirement (0.2.8 removes
  `ExtraPower`/`ExtraToughness` only after the layer engine subsumes them).
- 2026-11 (0.2.9) — pump→modifyPT rename-with-compat. The file spelling stays
  valid (loader alias, validated under legacy rules) while the manifest reports
  only the dispatch name; pre-0.2.9 log entries still fold (applier stores
  entries verbatim).
- 2026-11 (0.2.10) — 616.1 interactive ordering as propose/commit with fresh
  `Seq` at resume. Proposals are unsequenced (`TargetEventSeq == 0`, nothing
  logged); main event commits first at resume, applied/retired facts cite it.
  `DecisionLoggedEvent` takes the audit position: after the applied facts.
- 2026-11 (0.2.10) — Menace M1 simplification (menace = "must be blocked by two
  or more"; the fuzz blocker auto-adds a second eligible blocker when one is
  missing, returns false when illegal). Keeps random games legal without a
  full constraint solver.
  *Retired by 0.3.41 (D67 (5)): the engine itself enforces every "can't be blocked except by N or more" minimum.*
- 2026-11-11 (0.2.12) — Spell-position shields are controller-anchored
  (`ControllerIndex` snapshot on the entry; `ControllerOf` prefers it). The
  granting spell object may cease to exist (Twincast copies), so derivation
  from the battlefield source would dangle; the snapshot survives it.
- 2026-11-12 (0.2.14) — The 0.2→0.3 schema split rather than silent absorption.
  The `mode` addition on `gainLife`-instead failed the 0.2 machine gate
  (`versionOk: false`); per I13 the field ships in a new 0.3 version name while
  `card-dsl.v0.2.json` stays byte-identical. The `versionOk: false` interim
  proof was deleted; the `versionOk: true` v0.2-vs-v0.3 proof stands.
- 2026-11-12 (guardrails 3a) — No-behavior guardrails before further slices:
  `docs/INVARIANTS.md` (code-matching only; contradictions reported, never
  silently resolved), `docs/ARCHITECTURE.md` + `docs/DECISIONS.md` (this file)
  kept current every changeset, `InvariantTests` (one test per invariant),
  Comprehensive Rules effective-date pin in the manifest from one constant,
  format data homed in `src/data/formats.json`. Engine stays 0.2.14: the
  manifest gains one additive key, no existing test changes meaning.
- 2026-11-12 (0.2.15) — Combat-only damage scope as an enum-valued
  `replaces.damageScope` (all|combat) rather than a boolean, so the machine
  schema-diff gate observes the addition and justifies the 0.4 bump (a
  boolean property addition is gate-invisible: no enum/required/narrowing
  delta). The gate lives in `ScopeDamage`, the predicate both commit paths
  already share (`CandidatesFor` + `TryApplyOne`), so listing and ordered
  application agree by construction — including under 616.1 `ApplyOrdered`.
  Combat scope is allowed on any damage replacement (preventDamage and skip
  both route through `ScopeDamage`) and rejected on every other event. The
  flagged combat-only + general-shield ordering interaction is covered by a
  same-event both-orders test (different attribution, same final life), not
  by an engine special case.

- 2026-11-13 (0.2.16) — Cross-kind instead as a fixed pairing table (draw→draw/damage, gainLife→lifeGain/damage flat-only, createToken→draw/damage with a nested token object) rather than an open node matrix: every unlisted combination stays a named loader rejection, so the surface cannot grow by accident. Emitting edges read the already-reduced remainder (CR 616.1c) with the controller as beneficiary; a zero remainder is a no-op, proved by a both-orders test with genuinely different outcomes. The exclusion set is one kind-independent entry-id set (the per-shape drops are fixed); tokens are a sink by construction (TokenCreatedEvent never re-enters replacement) plus an explicit invariant against future slices routing token creation. Schema 0.5: the instead-node enum addition (+createToken) is gate-observed, so minor covers it (no 0.3-split-style absorb debate this time).
- 2026-11-12 (0.2.16, build shapes) — Both build shapes are required gates.
  Finding at the Claude Code handoff: every prior "327/327" was produced by the
  browser Roslyn harness, which compiles engine + tests as one assembly, where
  `internal` is visible. The documented two-project build
  (`dotnet run --project src/MtgEngine.Tests`) had never compiled: tests read
  three `internal` `DslVocabulary` sets across the assembly boundary. Fix:
  `InternalsVisibleTo("MtgEngine.Tests")` rather than making the sets `public`
  (no API widening for a test-only need). The harness shape is kept in the repo
  as `tools/single-assembly/` (paths relative, no warning suppression) and every
  slice must pass in both, so neither shape can drift unobserved again.
- 2026-11-12 (0.2.17) — I19 (token creation is a replacement sink) is pinned
  structurally as well as behaviourally. With zero candidates `AppendReplaced`
  commits exactly like `Append`, and no replacement arm matches a
  `TokenCreatedEvent`, so routing token creation through `AppendReplaced` changes
  no observable outcome and a behaviour-only test cannot fail on it (shown by
  ablation: the three live token tests stay green under it). The invariant's
  value is that it stops the routing *before* a token arm makes it matter, so
  the test reads the engine's IL: no `TokenCreatedEvent` construction site calls
  `AppendReplaced`, and no routing method (`AppendReplaced`, `CandidatesFor`,
  `Apply`, `ApplyOrdered`, `TryApplyOne`) references the type. The IL walker is
  test-only reflection (I1 unaffected) and runs in both build shapes.
- 2026-11-12 (0.2.17 guardrails) — The zip-era browser Roslyn harness
  (devkit `managed` compileCSharp → `TestRunner.RunAllExceptFuzzJson` +
  `FuzzTests.RunSeedRangeJson`) is retired as a gate. It is not reachable from
  the Claude Code sessions, so it cannot be run per slice, and the I19
  structural half could not be tried on it. `tools/single-assembly/` stays a
  required gate in its own right: it is the one-assembly compile, where
  `internal` is visible everywhere. Because an untested runtime may still run
  the suite, I19's structural half throws `SkipException` (reported as SKIP
  with a reason) when method IL cannot be read; a skip is never a pass.
  `index.html` / `main.pjs` remain in the tree as artifacts of that era.
- 2026-11-12 (0.2.17 guardrails) — The fuzz gate runs seeds 0–999, matching
  every fuzz log recorded before 0.2.17 (the dotnet test had drifted to
  1–1000, leaving seed 0 uncovered).
- 2026-11-12 (0.2.18) — DSL version acceptance is a table
  (`DslVersion.Accepted`), not a range. The range rule (MAJOR 0, MINOR <= 5)
  accepted `0.0` and negative minors, versions with no schema behind them,
  which contradicts I9 (a construct the engine has no definition for must not
  load silently). Reviewer ruled this a fix, not a regression. The range check
  stays first so every old rejection text is unchanged; PATCH stays tolerated.
  A test ties the table to `src/schema/` in both directions, so cutting v0.6
  is one table entry plus one schema file, and the manifest's `dslAccepted`
  moves with it (I12/I13).
- 2026-11-12 (0.2.18 docs + I1) — Reviewer confirmed the browser harness's
  retirement as a gate; its page and driver (`index.html`, `main.pjs`) are
  deleted (supersedes the note above that they remain in the tree).
  `Formats.LoadFromFile` is deleted and I1's filesystem boundary is now
  enforced from IL by `Test_Inv01`. The engine-library exception is exactly
  `Describe.RunFile`, because I1 already names it; the alternative (moving it
  into the test project next to `CheckCard.RunFile` / `SchemaDiff.RunFiles`)
  is a structural change left for a ruling.
- 2026-11-13 (0.2.18, I9) — Enum-valued fields are type-checked once, up
  front, per card (`NonStringEnumField`), instead of at each read site. The
  loader read many of them with `ValueKind == String ? … : default`, so a
  number silently fell back to the default (a non-string `layout` loaded as
  normal), and a few with a bare `GetString()`, which crashed the loader. One
  pre-pass keyed by field name closes every site at once, including ones
  added later, and makes the reason uniform (`<field> must be a string (got
  <kind>)`). This is safe only because each listed name is string-typed
  everywhere it occurs in the schema (checked against v0.5); a future schema
  that gives one of these names a non-string meaning must take it out of the
  table first. The property test mutates every such field in every shipped
  card, so a new silent or crashing read is caught without a new test.

- 2026-11-13 (0.2.18, I14) — I14 reworded: format data is data, not per-card
  code. `formats.json` is the source; `Formats.EmbeddedJson` is the engine's
  copy, because I1 forbids runtime file reads. The old wording ("lives in
  external data files, never in code") was already contradicted when
  `LoadFromFile` was deleted for I1; the embedded string has been the only
  runtime path since. The guard moved to the test: it locates the file like
  the schema-file test does, a missing file FAILS (the old test swallowed every
  exception and passed with no file on disk), and the two copies must be equal.

- 2026-11-13 (0.2.18, gates) — Gate 2 (single-assembly) is build-only; it
  supersedes the "both shapes are gates" wording of 0.2.17 and the CONTRIBUTING
  step 2 it fed. The shape is the permissive one (the 0.2.17 finding: it passed
  while the two-project build did not compile), and its only consumer, the
  browser harness, is retired, so running the suite twice bought nothing but CI
  time. It is still built, with recursive `**/*.cs` globs, so a missing or
  stray file cannot slip in. CI also skips pushes that touch only `reports/` or
  `rulings/` (a report-only SHA therefore has no run of its own).

- 2026-11-14 (0.2.19, manifest limits) — Every capabilities key is now a table the loader
  consults (I12 covers all of them). `spellTriples` is authoritative for spell-effect shapes; the
  loader checks membership first and the switch only reads parameters, so a shape cannot be
  accepted by the manifest and rejected by the loader (or the reverse). `effectTargets` stays as
  a derived union for compatibility and is deprecated. Reason strings stay unexported. Rejected:
  a hand-kept parallel list per key (the drift I12 forbids).

- 2026-11-14 (CR pin) — `RulesVersion` moved from 2025-11-07 to 2026-06-19, the newest Comprehensive Rules text
  retrievable. The old edition could not be fetched, so a rule-by-rule diff of cited rules was not possible; the
  walkthrough's §0 rules were verified against the new text only. No dated 2025-11-07 edition was found (editions
  seen: 2025-06-06, 2025-11-14, 2026-02-27, 2026-06-19). Rejected: keeping the old pin (it would label citations with
  a text nobody could check).

- 2026-11-14 (v0.6 design, approximation) — For an Aura entering other than by resolving (CR 303.4f), the entering player's host choice is made before 616.1 ordering, not after (the CR order is the reverse; 614.12a puts entry choices before the permanent enters). Accepted (ruling f9ee7a7 ask 4) only while no DSL effect can put an Aura onto the battlefield uncast. Also decided: `RejectionCauses` codes (not reason strings) will be exported in the manifest. Design: `docs/walkthroughs/2026-11-14-v06-design.md` §7.2. Rejected: building the faithful form now (it adds a staging shape to pause/resume for no reachable card).

- 2026-11-14 (SBA approximation) — `RunOneSBA` performs **one action per pass** and re-runs; CR 704.3 says all applicable SBAs are performed simultaneously. Observable example: two creatures with lethal damage where one gives the other -2/-2 die one after the other, so the second can survive. Known approximation, not attachment-specific (second opinion finding 9). For attachments the 704.5m/n/p checks run after 704.5f/g/j, which matches the rules' end state in every constructed case. Rejected: a simultaneous SBA pass now (own walkthrough later; see HANDOFF).

- 2026-11-14 (0.3.0 slice A1, v0.6 loader) — v0.6 acceptance is table-driven and independent of the legacy parser: `V06Tables` rows are the manifest (key `v06`) and the only thing `V06Checker` reads, so the manifest oracle (which reads the serialized JSON alone) and the loader agree by construction and by test. A supported v0.6 card is *reduced* to the v0.5 shape and handed to the unchanged legacy `ParseCard`; a card the checker rejects loads unsupported with a `RejectionCauses` value and never reaches ability parsing. Reason strings stay unexported. Constraints are data (`implies`/`forbids`), not code, so a constraint cannot exist in the loader and be missing from the manifest. Rejected: a second hand-written v0.6 parser (drift, I12); moving v0.1-v0.5 onto the new path in the same slice (that is A2, behind the lowering-equivalence gate).

- 2026-11-14 (0.3.0 slice A2, selectors + lowering) — `Selectors` is the only place selector semantics live; it reads a characteristics view its caller computed (I21), never game state. Static entries keep their pre-0.6 word in the log and resolve it through the shorthand table at match time, so no log shape changes and old logs replay unchanged; the 613.8 read set is derived from the selector's fields. v0.1-v0.5 cards are lowered and take the v0.6 path; a pre-0.6 card that ends unsupported keeps the pre-0.6 reason text (reason strings are unexported, and pre-0.6 files must load as before) and gains a cause. Vocabulary that was free text before 0.6 (card subtypes, copy `except.types`) is enforced only in 0.6 files. Equivalence is proven continuously: every test run parses every pre-0.6 card both ways (`LegacyCrossCheck`). Rejected: storing selectors in `ContinuousEffectEntry` now (a log-format change with no behaviour to show for it; revisit with the origin flag before slice B's resolution-created effects); deleting the pre-0.6 parser (the v0.6 path reduces onto it until slices replace its arms).

- 2026-11-14 (CR pin 2026-11-06) — `RulesVersion` moved to 2026-11-06, the official edition the user supplied (PDF; text
  conversion by the reviewer, committed at `docs/cr/MagicCompRules_20261106.txt` with the 205.3 subtype JSON and the
  2026-09-25 -> 2026-11-06 rule diff). From here on walkthrough CR claims quote that file, not a summarising fetch. Rules
  712-733 were renumbered in this edition; every citation in docs, comments and tests was checked against the file
  (`docs/cr/citation-audit-20261106.md`). Rejected: keeping 2026-06-19 (we now hold a newer primary text).

- 2026-11-14 (0.3.1 slice B1, activation path) — An activation makes every choice first (each answer audit-logged, nothing
  else) and then commits in one run: the stack item (`AbilityActivatedEvent`, 602.2a), mana, tap/untap, counters, then the
  routed costs (pay life, discard, sacrifice self, in that fixed order) and priority back. A 616.1 pause inside a routed cost
  is a new staging shape, `ActivationRemainder`, holding intent-only steps rebuilt from live state when they run (I18); a step
  that is no longer payable at resume is an engine bug and throws. Declared approximations: 601.2h lets the player order
  costs; the engine uses one fixed order (no observable difference found: no player gets priority and no trigger is put on
  the stack between them). Mana is pool-first (no mana abilities mid-payment, as for spells). Ward stays an added cost (702.21a
  makes it a trigger; same model as spells). Summoning sickness reads `TurnMarks`, folded only from the new
  `PlayerTurnBeganEvent`, so pre-B logs (which lack it) rebuild to their recorded hashes; every new field serializes only when
  set. Rejected: copying the spell path (pays mana before the move, has no cancel), and a `LastTurnStarted` folded from
  `TurnStartedEvent` (it would change every pre-B state hash).

- 2026-11-15 (citations) — The 13 wrong citations of `docs/cr/citation-audit-20261106.md` are fixed in code comments, test
  messages, `DESIGN.md`, `COMPILER_README.md` and the slice-B walkthrough (ruling 7ed61a8 F2). CHANGELOG, DECISIONS, reports and
  rulings keep their historical numbers; the audit file maps old to current.

- 2026-11-15 (0.3.2 slice B2, DSL 0.7 + resolution effects) — **Schema v0.7 is cut** (MINOR): the v0.6 effect-node enum and
  `effectV06.properties` are closed, so `pump`, `grantKeyword`, `gainControl` and the `addMana` slots `amount`/`orColors` cannot
  be absorbed into v0.6 (I13). Table entries carry `since`; the checker and the oracle drop an entry for a file below it.
  Lowering (v0.1-v0.5 -> v0.6) treats a 0.7 slot as no slot (dropped, its pre-0.6 meaning). **Effect lists** run through
  tails (`AbilityEffectsTail`), so a 616.1 pause inside one effect resumes with the rest. **Resolution-created entries**
  (`Origin = resolution`) lock their set as object ids at creation (611.2c), take their own creating event's Seq as timestamp
  (613.7b, applier-checked), name the resolved controller (113.7a) and are never retired with their source; in 613.8
  ordering they read neither controller nor types (`EffectHooks.OpKeyFor`). **Mana abilities are derived** (605.1a, with the
  2026-11-06 library criterion: an effect that draws disqualifies) and run without a stack item (`ManaAbilityActivatedEvent`,
  stack id -1 in staging); a color choice is a `ManaChoiceRequest` asked after the costs. Only the legacy land shape keeps
  `produces` (golden logs unchanged); a creature's `{T}: add` is a generic ability (302.6 now applies to it). Rejected:
  declaring mana abilities in the DSL; snapshotting the affected set as a selector re-evaluated later (that is the static path).

- 2026-11-19 (ruling 9be8fc7 §2, INT-1) — **Declared approximation: a 616.1 order choice inside an SBA loop is not an
  optional action.** INT-1 rules that a replaced SBA counts as performed, so a skip that leaves a creature lethally
  damaged loops; 104.4b/733.4 make a loop of only mandatory actions a draw, and loops containing an optional action are
  not. No source found settles whether choosing the order of applicable replacement effects (616.1) is "optional"; the
  engine treats it as a required choice, so such a loop is mandatory and the game is a draw. Implementation: D1.

- 2026-11-19 (0.3.3, ruling 9be8fc7) — **Contract fixes.** (1) Schema v0.8 fixes the `$defs/ability` double match by making
  that `oneOf` an `anyOf` over the same branches, not by removing the legacy branches (that would be breaking: MAJOR) nor
  by patching v0.6/v0.7 (I13); `schema-diff` classifies oneOf -> anyOf over identical branches as a loosening (MINOR).
  (2) Schema conformance runs in Python in CI, so the engine projects stay free of NuGet; its input is what the loader
  accepted during the suite (a test seam), because test cards are built inline. The stamped v0.6/v0.7 schemas are read
  with the F1 fix as the only allowance. (3) A v0.6+ card's keys are checked against `v06.cardFields` and `layout`
  exactly; lowered pre-0.6 cards keep their old reading so their logs and verdicts are unchanged. (4) The compiler's
  fixture is never edited; every engine/compiler difference is listed by reason in an engine-side file and the test
  fails on an unlisted or stale entry.

- 2026-11-19 (0.3.4, D1 Part A, ruling 1641bdf) — **SBA loop: fixed point by state equality, the mark is engine memory.** A pass
  that acted and left the whole `GameState` unchanged (`GameSerialization.StatesEqual`, the replay comparator) ends the game as a
  draw (`GameEndedEvent`, Winner null; INT-1, 104.4b). No field is excluded from the comparison: `GameState` has no per-event
  counter (Seq lives in the log; `Next*Id` move only on creation), and the replaced pass changes no field (pinned by test 1).
  **The mark exists only across a 616.1 pause, and 616.1 staging is not logged (I18);** a bug trap (`CheckSbaMark`) requires it to
  be null whenever `AutoAdvance` returns with anything else pending. The 5000-iteration guard stays as a bug trap, not the detector.
  Rejected: a cap as detector (cannot tell a loop from slow progress); the mark in `GameState` (a new event per acting pass, every
  golden log with an SBA would change).

- 2026-11-19 (0.3.4, D1 Part B, ruling 368d9d7) — **Layers 2 and 4: one battlefield-wide 613.8a-c pass per state.**
  `EffectHooks.LayerPass` applies the layer's entries one at a time: an entry that depends on no other remaining entry (judged
  on the running controllers/types of every battlefield object: what it applies to and, in layer 2, what it does, INT-2);
  if all remaining entries wait on dependency loops, the earliest-timestamp member of a loop that depends on nothing outside
  itself (613.8b); re-evaluated after each application (613.8c); ties by entry id. Objects that are not the state's battlefield
  object (probes of departed objects) replay the pass's order against their own values. Memoised per `GameState`
  (`ConditionalWeakTable`; speed only, pinned). Retired: the structural `LayerOpKey`/`DependencyOrder`/`OpKeyFor`/
  `Selectors.Reads` and the whole-set timestamp fallback. Kept as an approximation: layers 5-7 still read a static's "you" as
  its source's stored controller. Rejected: per-object dependency (wrong in a two-entry case, walkthrough §1.3); computing the
  order once (613.8c). Cost O(k^3 N) per pass (k layer-2/4 entries, N battlefield objects), once per state.

- 2026-11-20 (0.3.4, D1 Part C, rulings 368d9d7 and f215951) — **704.3: one check is one event, gathered from S0.**
  `RunSbaOnce` gathers every applicable action from S0 (losses 704.5a/b; moves 704.5f/g/j, each object once) and logs a
  `StateBasedActionsEvent` marker first (no-op applier, I16), then the moves in S0 battlefield order (each its own 616.1 event
  through `MoveZone`), then one loss per loser in seat order (104.4a through the existing applier; 800.4a after the deaths).
  Inside the batch, S0 is looked back at: replacement candidacy (INT-3, `ReplacementEngine.EvalState`), the members' LKI and
  their leaves/dies ability view (603.10a); the members' source retirements (611.2a, 707) are logged at the batch end.
  **Reading S0 at a resume is consistent with I18:** S0 is fixed history, like an LKI, not a snapshotted outcome; each member's
  candidates and outcome are still computed when its turn comes. The batch context (`_sbaBatch`) is engine memory with the
  same lifetime as the INT-1 mark (only across the batch's own 616.1 pauses; `CheckSbaMark` traps any other survival, and now
  also runs at every `SubmitDecision` return, because a resume that pauses again returns without `AutoAdvance`). A pause stages
  an `SbaBatchRemainder` (remaining moves, losers). Rejected: one event for everything (each move needs its own replacement
  pass); no marker (adjacent checks indistinguishable); sources last (fails when members are each other's sources). Supersedes
  the one-action-per-pass approximation (2026-11-14).

- 2026-11-20 (0.3.5, slice AE, ruling f6ebf39) — **Attachment is state on the attachment; 704.5n runs first in the 704.3
  batch; 613.7e through one effective timestamp.** `GameObject.AttachedTo` (+ `AttachTimestamp`) and one `AttachedEvent`
  (reasons `equip`, `sba 704.5n`), a direct append (I20). `HostOf` is the only reader; a host that left leaves a stale id
  read as unattached, with no event (701.3d, v06 §12.10). 704.5n is gathered from S0 and performed right after the marker,
  before the moves: it is unreplaceable, never pauses and nothing later in the batch reads it (INT-3 looks back at S0), so
  `SbaBatchRemainder` and the pause/resume staging are unchanged. "Equipped creature" is selector `relation:"host"`, matched
  from `SelectorContext.HostId` computed by the caller (I21 holds); implemented only for `grantKeyword` (layer 6) and
  `modifyPT` (7c), where no 613.8a dependency can arise (no `staticAffected` word matches a noncreature artifact), so
  `LayerPass`/`LayerOf` are unedited; to be re-argued when Auras bring layer-4 host statics or an Equipment can be a creature.
  613.7e: `EffectiveTimestamp(entry) = max(entry.Timestamp, source.AttachTimestamp)` at every ordering site, `LayerPass`
  included (a no-op in AE; the A2 digest is unchanged). Rejected: `AttachedTo` on the host (one Equipment, one host, 301.5c);
  routing attach through `AppendReplaced` (no replacement exists; I19 re-proof for nothing).
  **CR reading (ruling f6ebf39 ask 2):** a host static applies to the attached permanent whatever its types (301.5a, 611.3a),
  including a host that has stopped being a creature until 704.5n unattaches it; that window closes before any player gets
  priority. If a card ever makes it observable, it becomes an INT entry.
- 2026-11-20 (0.3.7, slice E1, ruling 4ff86d6) — **One event is one trigger group; leaves watchers look back to its S0 and the
  logged LKI.** A triggered ability whose `trigger.source` is a selector over permanents (a *watcher*) is detected once per
  group (`EngineWatchers.cs`): an SBA batch, one destroyAll resolution, one `CreateTokens` call, or a single move (INT-4).
  Leaves/dies watchers are the permanents on the group's S0 battlefield (members included, 603.10a) and match each mover by its
  logged `LastKnownInfo`; enters watchers read the state after the group (603.6a). Self-sourced triggers keep the per-move
  path (`TriggerDef.Source == null`), so no trigger is queued twice. Groups are engine memory like `SbaBatch` (trapped by
  `CheckSbaMark`); S0 is fixed history, so I18 holds. **Deviation from the walkthrough:** a destroyAll group's S0 is taken when
  the resolution starts, not at its first member's commit; nothing between the two changes an object (a 616.1 pause logs only
  the decision), and it matches D1's gather state for the SBA batch. A destroyAll member's LKI and self leaves-abilities now
  look back to that S0 too (603.10a), as SBA batch members already did.
  **Golden-log byte changes (ruling 4ff86d6 asks 3, 6).** (a) `LastKnownInfo` gains `types` and `subtypes` (always written for
  E1-era logs: every zone-move event, `TriggerQueuedEvent.LastKnown`, a stack item's `SourceLki`), `isToken` (written when true)
  and `attachments` (`[{id, definitionId}]`, written when non-empty). Detection reads LKI rather than an in-memory S0 because a
  departed object's characteristics must be on the log for replay and review (second opinion #10), and a host's attachments
  can't be read through `HostOf` once it has left (I20). (b) `GameObject.isToken` (written when true), set on the object of
  every `TokenCreatedEvent` (plain and copy tokens) and kept across zone moves; on the object, not the definition, because a
  token copy of a nontoken card is a token (707.2). Pre-E1 logs read both as absent (null/false).
  **Declared approximations.** (1) *Removed in 0.3.7 T1 (ruling a079afb finding 1):* a watcher's "controller you/opponent"
  now reads the mover's controller as S0's layers derive it (leaves) or the after-state's (enters), not its stored one;
  pinned by `Test_E1_T1_StolenCreatureDies_ThiefsWatcherTriggers` with a stored-controller ablation. (2) *Removed in 0.3.8 (ruling b40c0c9 ask 1):* declaring attackers is one event, now
  part of INT-4 (508.1m, 508.3d). (3) Watcher
  intervening-if clauses are checked against live state at trigger time, as every other trigger's are (603.4).
- 2026-11-21 (0.3.8, slice E2, ruling b40c0c9) — **Attack and combat-damage triggers through the same groups; damage
  triggers are detected per event (INT-5).** Attack watchers run once per `AttackersDeclaredEvent` (INT-4) against live state
  (603.10: not look-back). Two new group kinds: `combat` (one combat damage step, 510.2; first strike and regular are two,
  510.4), open across the step's own 616.1 pauses (`CombatRemainder`), and `damage` (one "deals N damage to each ..." loop and its
  `DamageSetRemainder`). Every committed `DamageDealtEvent` with amount > 0 (120.8) is a member of the open one or an event of
  its own; `DetectDamage` handles both the self path and watchers: unqualified once per (source, event), recipient-qualified
  once per (source, matching player). **Behaviour change:** a self "whenever ~ deals damage" no longer triggers once per damage
  event (a trampler that damages a blocker and the player triggers once). Damage triggers are now controlled by the source's
  *derived* controller (603.3a); before, combat damage passed the stored controller. An Equipment's attack/damage trigger is the
  Equipment controller's (301.5d). Schema v0.10 (`trigger.combat`, `trigger.recipient` at position `damageRecipient`;
  `recipient: {of: permanent}` rejected by name); `selfScopedTriggerNeedsSelfSource` retired, `damageWatcherNeedsCombat`,
  `combatNeedsDealsDamage`, `recipientNeedsDealsDamage` added. Not changed: lifelink still credits the damage event's
  `SourceController` (stored for combat damage) — a finding, not part of E2.
- 2026-11-21 (0.3.9, ruling 7a205ad) — **Stored-controller sweep; I23.** Every rules read of who controls a permanent goes
  through the derived (layer-2) controller: triggers (upkeep/draw/end step, enters, token ETB), combat damage's
  `SourceController` (lifelink, 702.15b), hexproof/ward targeting and ward on ability costs (702.11, 702.21a), activation and
  mana-ability permission and cost re-validation (602.2, 605), intervening-if and `controls` conditions, replacement `scope:
  you`/damage scope and the 616.1 chooser (616.1), layers 5–7 "you" (retires the D1 approximation, DECISIONS 2026-11 D1 Part B),
  and LKI (603.10). Sites are grouped (`StoredCtl`); `EffectHooks.Ctl` reverts one group to the stored controller for its
  ablation. **Log byte change:** `LastKnownInfo.controllerIndex` now records the derived controller, so it differs from older
  logs only when the object was under another player's control. Allowlist rationale: appliers and construction carry the
  stored *base* the layer system starts from (613.1b needs it); the derivation reads it by definition. StackItem,
  ReplacementEffect and QueuedTrigger controllers are a different concept (the controller of an ability or spell, 113.8,
  616.1) and are out of I23's scope.
- 2026-11-26 (0.3.10, slice C1, ruling 5a5c02b) — An `entersBattlefield` self replacement (enterTapped / enterUntapped /
  enterWithCounters, optional `unless`) is never a stored entry: it acts only as its object enters (614.12), so the hook
  synthesises it from the definition the object would have on the battlefield (the copied one when a copy applies, 616.1c)
  every time a move is proposed, and again at a 616.1 resume (I18). Ids are deterministic and negative,
  -(oldObjectId*64 + abilityIndex + 1), index 63 for the card-level `entersTapped` flag (lowered to an enterTapped entry: one
  path; land play and spell resolution no longer pass the flag). Applications are modifications of the move event (counters on
  the event itself, 122.6), logged as `ReplacementAppliedEvent` with the negative id (the applier tolerates it and nothing
  else). The chooser is the player the object enters under (110.2a, 616.1). **Declared approximation (R-4/A2):** token creation
  stays a sink (I19 unchanged), so a token, including a token copy, never applies these entries (CR 614.12's Voice of All
  example shows the rules do). Deviation from ruling 5a5c02b §2's wording, kept on purpose: a token copy of a card whose
  card-level `entersTapped` is set still enters tapped, as before this slice (pinned by
  `EntersTappedTests.Test_EntersTapped_CopyTokenOfEntersTappedCreature`); only replacement-ability entries are ignored. The
  manifest states it as `entryReplacements.tokens: "ignored"`; it cannot name the gap per card. Pinned by
  `C1Tests.Test_C1_TokenCopy_IgnoresEntryReplacements_DeclaredApproximation`.
- 2026-11-26 (0.3.10, slice C1, ruling 5a5c02b) — Two declared approximations in the entry path. (1) 616.1f: a self entry that
  becomes applicable after an earlier effect redirected the object onto the battlefield ("if it would die, return it to the
  battlefield instead") is applied after the pass in presentation order; if two such entries conflict (enterTapped and
  enterUntapped on one card), their order is not offered as a choice (no vendored corpus card uses entry replacements yet: schema 0.11 is new). Pinned by
  `C1Tests.Test_C1_RedirectToBattlefield_AppliesSelfEntries`. (2) 614.12 reads the definition the object would have
  (copy included), not continuous effects that would remove its abilities once on the battlefield (a battlefield
  "lose all abilities" static does not switch off its "enters tapped"). Both lift when entry replacements route through the
  layer view (with `affected`, deferred).
- 2026-11-26 (0.3.11, slice D1, ruling 19f32e5) — "Add one mana of any color in your commander's color identity" is its own
  effect node, `addManaIdentity` (not an `addMana` slot: `addMana.color` is required in every version, and making it optional
  would change old files' verdicts). It reuses `ManaChoiceRequest` (no new decision type). The identity is read from the
  commanders' card definitions (`colorIdentity` data, 903.4a) at resolution, never from live characteristics; INT-7 settles
  colorless (no mana), no commander (no mana, 903.4f) and two commanders (combined). A second commander is
  `NewGameOptions.PartnerDefIds`, carried by an **additive** optional field `Partners` on `GameCreatedEvent` (omitted when
  null) and `PlayerState.PartnerDefId`; `EventSchema.Version` stays 2 because every older log replays unchanged.
  `controlsCommander` (activateIf, while, intervening-if) now also holds for the second commander. Deck legality against the
  identity (903.4's purpose) is not checked: decks are supplied as lists.
- 2026-11-26 (0.3.11, slice D2, ruling 19f32e5) — A predefined token (CR 111.10) is a DSL card held as data in the loader
  (`DslLoader.PredefinedTokens`; Treasure per 111.10a: colorless Artifact — Treasure, "{T}, Sacrifice this token: Add one mana
  of any color", i.e. costs tap + sacrifice self and `addMana` W or U/B/R/G) and parsed by the same v0.6 path as any card
  (I9: no per-card code). `createToken` gains `predefined` and `colors` (R-2); with `predefined`, the table's new field flag
  `requiredUnless` excuses `name`/`power`/`toughness`/`types` (the manifest exports it; the reference oracle reads it), and
  any characteristic field is rejected by name (111.10 modifications are not in 0.12). The `instead createToken` token object
  takes neither field. Token creation stays the I19 sink; `CreateTokens` now accepts artifact token definitions as well as
  creatures. The Treasure's ability is a B2 mana ability: costs and effect run in `CommitActivation` with no stack item, and a
  616.1 pause on the sacrifice uses B2's existing remainder (no walkthrough-list code changed). Mana stays pool-first (D29):
  the Treasure is activated before the spell's `ManaPaymentRequest`, not inside it.
- 2026-11-27 (0.3.12, slice E1, ruling f5a33fc) — A token in a zone other than the battlefield ceases to exist as a
  state-based action (CR 111.7, 704.5d), in the SBA module (I11): `RunSbaOnce` gathers every such token from S0 (id order),
  lists each as a `704.5d` action in the `StateBasedActionsEvent`, and logs one `TokenCeasedEvent` per token right after the
  704.5n unattaches and before the moves. Ceasing is not a zone change (I5, no 616.1 event, never pauses), so the
  pause/resume staging is unchanged. The new event type is additive (`EventSchema` stays 2, as D43). A dying token reaches
  the graveyard in one check and ceases in the repeated check (704.3), so its dies and leaves triggers have already
  triggered (111.7's note). **111.8 is a declared approximation:** the move path has no guard for "a token that has left the
  battlefield can't move again"; no shipped effect can move one object twice before state-based actions are checked
  (spells have one effect; triggered and activated effects have no move node; `instead moveZone` replaces the move; delayed
  triggers resolve after an SBA check). `Test_SliceE_111_8_Approximation_NoShippedDoubleMove` pins those facts and names the
  gap; adding a move node to a trigger or an activated ability, or a second spell effect, breaks it and reopens this entry.
- 2026-11-27 (0.3.13, slice F, ruling 8fc04fd) — **Adventurer cards (CR 716).** Data: card field `adventure` (schema 0.13,
  with layout `adventure`, on a nonland permanent card) holds the alternative characteristics; the loader parses it by the
  same path as any instant or sorcery into a second definition, `<id>::adventure` (`CardDefinition.AdventureId` /
  `AdventureOf`; 716.2c: one card). Casting: a new `PriorityActionType.CastAdventure` (appended; offered beside `CastSpell`
  when the Adventure's own timing and targets allow, 716.3a) runs the normal cast with the Adventure's definition, so the
  stack item is the Adventure; `SpellCastEvent.AsAdventure` (additive) sets `GameObject.AsAdventure` on the stack object,
  and the characteristics view (`EffectHooks.TryEffectiveDef`) returns the Adventure for it (716.3b; everywhere else the
  normal characteristics, 716.4). Resolution: `MoveSpellToGraveyardOrCeasePausable` sends a resolving (`"spell resolved"`)
  Adventure spell to exile instead of the graveyard (716.3d), read when the move is proposed, so a resolution resumed after
  a 616.1 pause reads it fresh (I18); the move goes through `AppendReplaced` like any other. `AdventureExileTail` wraps the
  resolution tail and, only if the committed move put that card into exile, logs `PlayPermissionGrantedEvent` (the
  controller, 716.3d) before the inner tail. Countered or fizzled spells keep the graveyard. Permissions live in
  `GameState.PlayPermissions` (null when empty, so older logs keep their hash); the move and cease appliers drop an entry when
  its object leaves exile (400.7). The exiled card is offered as `CastSpell` with its normal characteristics and timing,
  never `CastAdventure`. Copies: a spell copy keeps `AsAdventure` and has the Adventure's definition (716.3c).
  `EventSchema` stays 2 (additive fields and event type, as D43).
- 2026-11-27 (0.3.13, slice F, ruling 8fc04fd Q3) — **Declared approximation:** a copy of an Adventure spell ceases at
  resolution through the existing I17 path (707.10a) instead of being exiled first and ceasing as a state-based action
  (INT-8 point 2). The gap: no "put into exile" move is logged for the copy. Nothing observable depends on it: no shipped
  trigger or replacement watches cards being exiled, and the copy could never be cast (it isn't a card). Pinned by
  `Test_F_Copy_IsAnAdventure_CeasesWithoutExile_D47`; an exile-watching trigger or replacement reopens this entry.
- 2026-11-27 (0.3.14, slice G, ruling eb03fc5) — **Three small structural choices for Bofur and Glóin.**
  (1) *Per-value version gates.* A new enum value inside an existing field (`targets: targetArtifactOrCreatureYouControl`,
  trigger `on: firstMainPhase`) is gated by `FieldSpec.ValuesSince` (manifest `valuesSince`: value → first schema MINOR).
  A file stamped below it fails as Vocabulary, in the loader's v0.6 checker and in the reference oracle alike; fields keep
  `Since`. Alternative rejected: a new field per value (the schema would grow shapes the compiler never needs). The two
  new shorthand words and `firstMainPhase` are v0.6-only (`V06OnlyShorthands`, as AE's equip target): a pre-0.6 file is
  rejected by name both ways, so the lowering cross-check stays equal. Two ability-scope constraints keep the shared node
  slots honest: `grantKeywordsNotActivated` (`keywords` is the spell shape) and `triggeredAddManaOneColor` (no `orColors`).
  (2) *Damage to a set of objects.* "Each creature your opponents control" is chosen when the spell resolves (no
  targets), read through the characteristics view (`Selectors`, I21) and dealt inside one damage group (one event,
  INT-5). If one hit pauses (616.1), `DamageSetRemainder` carries the remaining object ids (new trailing field
  `RemainingObjects`, default null, so older remainders are unchanged); at resume each remaining object is re-checked on
  the battlefield (I18). Spell-only: the activated table excludes the word (the activated path reads player sets only).
  (3) *Triggered `addMana`.* The color rides the trigger (`TriggerDef`, `QueuedTrigger`, `StackItem`, and an additive
  `TriggerPlacedEvent.ManaColor`, null when absent so older logs keep their hash). `EventSchema` stays 2 (additive, as
  D43). Glóin's trigger is not a mana ability (605.1b): it is put on the stack and resolves to a `ManaAddedEvent`.
- 2026-11-27 (0.3.15, slice H1, ruling 2b38e8b; walkthrough `docs/walkthroughs/2026-11-27-intrinsic-land-mana.md`) —
  **Intrinsic land mana (CR 305.6/305.7).** (1) *Derived, never stored (I10).* `EffectHooks.EffectiveManaAbilities` lists a
  permanent's mana abilities by index: one per basic land type in its derived subtypes when its derived types include Land
  (305.6's order W, U, B, R, G; `EffectHooks.BasicLandMana` is also the manifest's `v06.intrinsicLandMana`, I12), then its
  printed `Produces`; empty under a layer-6 `removeAllAbilities` (613.1f). `EffectiveProduces` is now the list's first entry.
  (2) *Fold on load (Q2).* A legacy-shape `{T}: Add [C]` whose color is a printed basic land type's symbol sets
  `CardDefinition.ProducesIsIntrinsic`; the read skips it, so an engine Plains has one ability that follows its derived type.
  (3) *Two abilities, not a color choice (Q1).* Each is its own `AvailableAction` with `AbilityIndex`; index 0 isn't
  serialized, so single-ability lands keep their log bytes. (4) *Gate (Q3).* `changeTypes` removing a basic land type is a
  named rejection until a set-subtype node ships (305.7's set form). No schema version (Q4): a rule of the game, every stamp.
- 2026-11-28 (0.3.16, slice I, ruling 8217061; walkthrough `docs/walkthroughs/2026-11-27-library-search.md`) —
  **Library search.** (1) *A resolution-time choice, like the mana-color and copy-target choices.* `StartSearch` sets
  `Pending` and stages `PendingSearch` (inputs only: spec, searcher, cause, tail); each answer is validated against the live
  library (I18) and AutoAdvance stops while one is pending. (2) *Moves.* Found cards move through `ContinueMoves` (I6), one
  trigger group when there are several (I22), then `SearchFinishTail` (close the group, shuffle, run the resolution tail); a
  616.1 pause stages a `MoveListRemainder` whose tail is that data tail. (3) *701.24b.* The found cards stay in the library;
  one `LibraryShuffledEvent` states chosen order + the shuffled rest, and only the rest consumes RNG (Q2). (4) *Filter.*
  `CandidateKind.Card` with a printed-characteristics view (no layer reaches a library), so I21 holds. (5) *Gaps named:*
  another player's library (`library` accepts `you` only), Auras (unsupported cards can't be in a library, O-10), changeling.
- 2026-11-28 (0.3.18, slice J Part A, ruling a47c668; walkthrough `docs/walkthroughs/2026-11-27-simultaneous-entry-and-leaving.md`
  §A3a) — **Simultaneous entry.** (1) *The batch is data.* `ContinueMoves` takes a nullable batch (non-null = one
  simultaneous event; today only a search's two or more found cards): the new ids of the earlier moves that entered the
  battlefield, read from their committed events. `MoveListRemainder` and `MoveResume` carry it across a 616.1 pause; a resumed
  move joins it from its committed event (I18). (2) *One view, not three filters.* `AppendReplaced` and the resume's
  `ApplyOrdered` evaluate on `BeforeBatch`: live state minus the batch as objects and as sources of continuous, replacement
  and copy entries (614.4, 614.12, INT-6). For an event that only adds objects this is the before-state (ruling a47c668 Q1);
  `ContinueMoves` fails hard if a batch would also remove a permanent. The outcome still commits to live state.
  (3) *603.6a.* A batch member's own enters triggers are queued after the last move, in move order, each citing its move;
  watchers already ran per group (I22). `CreateTokens` needs neither (no entry replacements on tokens, D41; no self ETB).
  Ablations `NoBatchExclusion`, `PerMoveEntryTriggers`.
- 2026-11-28 (0.3.19, slice J Part B, rulings a47c668 and 8e30398; walkthrough §B1a–B7) — **Leaving at any time.**
  (1) `LeavePlayer` appends `PlayerLeftEvent` (800.4a), then applies the §B2 rows: the leaver's own cast, activation, mana
  choice, copy choice or search is dropped, and a dropped resolution runs its tail (INT-11, 608.2m); everything else is kept.
  A kept request is re-raised: the same request when its options are unchanged, a new id when they changed, reversed when
  a required target has no legal option left (734.1). A staged 616.1 event is rebuilt from live state: a subject that left
  is skipped (its tail/remainder runs), otherwise the candidates and the affected player are recomputed. (2) Tails finish
  without their stack item: no `SpellResolvedEvent` for a gone item; a `PriorityResetEvent` stands in (§B4b). (3) The turn
  continues without its active player (800.4j): no early `TurnStartedEvent`; priority, attacks and APNAP start at the next
  player in turn order. (4) Each effect kind's behaviour toward a departed player is the §B4a table. **Declared
  approximations:** (a) a choice the departed controller would make later goes to the next player still in the game (800.4g
  borrows 800.4h; no such choice is reachable today); (b) no copy is created of a spell that left the stack with its
  controller while the copy's targets are being chosen; (c) when a priority round is open, the leaver's pass doesn't count:
  the round restarts with the same holder (117.4; earlier passes are asked again). Pins: `PartBTests`, the leave test
  (`LeaveTests`, `LeaveForced`); ablations `ClearAllOnLeave`, `EarlyNextTurn`.
- 2026-11-28 (0.3.21, cost modifiers part 1, ruling d4391ad; walkthrough `docs/walkthroughs/2026-11-28-cost-modifiers.md` §3,
  §4, §6) — **One cost module.** (1) *I11 extension.* `Costs.cs` is the only place a total cost is worked out:
  `SpellTotal` (casts: the definition being cast, the Adventure's for an Adventure) and `AbilityTotal` (activations: ward
  only in part 1). `GameEngine.TotalCastCost` / `TotalAbilityCost` delegate to it; `WhyCannotActivate` reads it with no
  targets. Only `Costs` and `EffectHooks.EffectiveCostModifiers` read a card's cost modifiers. Pinned by
  `Test_Inv11_CostTotalsLiveInCosts` (IL scan with a control). (2) *Order* (INT-14): base + increases − reductions (generic
  only in part 1), each component floored at {0}, then ward (D29; no longer a cost, D94), which no modifier changes. Ablations `ReductionsFirst`,
  `NoFloor`. (3) *Lock-in* (601.2f): the total is computed when the payment request is raised and stored in the staging
  (`PendingCast.LockedCost`, `PendingActivation.LockedCost`); the payment pays it. No new event: the request carries the cost
  and is logged (I8). (4) *Reads:* a static modifier is evaluated against its source's derived controller (I23) and a
  characteristics view of the spell built in `Costs` (I21): its types and subtypes, the caster, and its colours from its mana
  cost (105.2, 202.2a), not `colorIdentity`. **Declared approximation:** the reduction order of 601.2f is not offered (the
  same as D29's fixed cost order): with generic-only reductions after every increase it can't change the total.
- 2026-11-29 (0.3.22, cost modifiers part 2 and printed colours, ruling 11dcff7; walkthrough `docs/walkthroughs/2026-11-28-cost-modifiers.md`
  §1, §4, §6) — **D54.** (1) *Counted amounts.* `per` (the amount once per matching permanent) and `totalManaValue` (generic =
  their total mana value, 202.3) count battlefield permanents through a view `Costs` builds (derived controller, types,
  subtypes, colours; printed supertypes; token; attacking per 506.4), "you" = the modifier's controller (self: the caster or
  activator). They are read when the total is computed, so they are locked in with it (601.2f); ablation `NoLockIn`. The
  selector sits at `effectCount` (the `count` amount's position) with an implemented-fields list (`countFields`); no new
  counter. (2) *Activated abilities* (602.2b): same function and order as spells, ward after. A static modifier's `affected`
  reads the ability's source permanent; `keywordAbility: equip` matches the equip keyword's expansion only (the reducer marks
  it, `ActivatedDef.Keyword`); `targeting` matches an announced target (ablation `NoTargetFilter`). The ability-level self
  modifier (W4) is `ActivatedDef.SelfCostModifier`. (3) *Target before price* (601.2c then 601.2f): `WhyCannotActivate`
  prices only untargeted abilities; a targeted one is affordable if some legal target makes it payable
  (`AbilityTargetOptions`, already per target). (4) *Printed colours* (P1, 202.2a/b, 204): one function, `PrintedColors.Of`
  (colour indicator `colors` if present, else the mana cost's coloured symbols), stored in `CardDefinition.Colors`; layer 5
  and `Costs.SpellView` read it; `colorIdentity` is `CardDefinition.ColorIdentity` (commander identity, 903.4); ablation
  `ColorsFromIdentity`. **Declared approximations:** abilities that set colour (devoid, 702.114) are not modelled; "historic"
  (700.6) is not expressible (Excalibur refused); `affected` for an activated ability reads the source's controller (the
  activator in every case 602.2 allows from the battlefield).
- 2026-11-29 (0.3.23, command zone part A, ruling 4a1c595; walkthrough `docs/walkthroughs/2026-11-29-command-zone.md` §1, §2,
  §3.1, §4, §5, §6) — **D55.** (1) *Two modes.* `NewGameOptions.CommandZone` (with `StartingLife`) puts commander cards in the
  command zone (`GameCreatedEvent.CommandZone`, `GameState.CommandZoneMode`); name mode (D1's `CommanderDefIds`) is unchanged
  and the two can't be combined. (2) *Commander identity (903.3).* `GameObject.CommanderKey` = the card's setup id, carried by
  the two sites that carry `IsToken` (`MoveZone`, `RebuildProposed`); never set on a token, token copy or spell copy. The tax
  count (`PlayerState.CommanderCasts`) and the damage record (`PlayerState.CommanderDamage`) are keyed by it; ablations
  `NoKeyCarry`, `PerObjectCount`. (3) *Casting (903.8).* The existing `CastSpell` action on a command-zone object the player
  owns; `SpellCastEvent.FromCommandZone` is the counted fact. The tax is an additional generic cost added to the base inside
  `Costs.SpellTotal`, before increases and reductions (601.2f), locked in with the total; ablation `TaxAfterReductions`.
  (4) *704.6d.* `RunSbaOnce` asks each offer (owners APNAP, then id) before it performs anything; answers are engine memory
  (`_czAnswers`) re-applied to a fresh gather at each resume (I18); a "yes" is a member move of the batch (graveyard/exile →
  command, reason `704.6d`), a "no" is `CommanderReturnDeclinedEvent`, which sets `GameObject.CommanderReturnDeclined` (a new
  object clears it), so "put there since the last check" = "not yet offered at a check". The INT-1 mark survives an ask
  (re-keyed like a 616.1 pause). One decision type, `CommanderZoneChoiceRequest` (rule `704.6d`; 903.9b in part B). With
  several offers, the earlier answers' `DecisionLoggedEvent`s precede the batch they feed (the facts commit with the last
  answer). A leave drops the staged answers; the check asks again from live state. Ablation `NoDeclineFlag`. (5) *Commander
  damage (903.10a).* The engine states `DamageDealtEvent.CommanderKey` from the source's own object on combat damage only
  (rebuilt from the live source at a `DamageResume`); the applier adds the committed amount to a player recipient; 704.6c is a
  loss in `RunSbaOnce`. Ablation `NonCombatCounts`. (6) *Controls a commander* (INT-16): one reader,
  `EffectHooks.ControlsCommander`, for activateIf, intervening if and asLongAs; command-zone mode reads the key on any
  battlefield permanent the player controls (I23). Ablation `CommanderByDefId`. **Declared approximations:** (a) ruling
  4a1c595 Q4: commander damage dealt by a leaver's commander keeps counting toward 704.6c (903.10a "over the course of the
  game"; 800.4i points the same way; no direct ruling); (b) part A has no 903.9b: a commander put into a hand or library goes
  there (HANDOFF O-25); (c) a commander can't be cast from the command zone as an Adventure (no such commander in the pools).
- 2026-11-29 (0.3.24, command zone part B, ruling 04ed6c9; walkthrough `docs/walkthroughs/2026-11-29-command-zone.md` §3.2, §6;
  ruling 4a1c595 Q2/Q3/Q5) — **D56.** (1) *A rules-made candidate.* For an event whose subject (the moved or drawn object) is a
  commander card in command-zone mode, the engine passes a `CommanderContext`; `ReplacementEngine.CandidatesFor` then adds a
  `commanderReturn` candidate whenever the event would put that card into its owner's hand or library (a draw included,
  INT-17). It is never stored; its id is the self-entry encoding with ability index 62, `-(OldObjectId·64 + 63)`
  (`ReplacementEngine.CommanderReturnIndex`), and the loader rejects by name a card whose replacement abilities would reach
  index 62 (I15; the C1 self-entry bound drops from 63 to 62). It is presented last and never put in the 614.5 exclusion set
  (`ChainExcluded` skips it). Events without a commander subject get no context, so their passes and log bytes are unchanged.
  (2) *The pass can stop.* `Apply` / `ApplyOrdered` read the owner's answers so far; when the pass reaches 903.9b with none
  left it returns `ReplacementOutcome.Ask` and the engine commits nothing (the reserved `Seq` is given back), stages the
  inputs on the existing resume record (`ReplacementResume.Order`: the chosen 616.1 order, null for the 0/1-candidate pass;
  `CommanderAnswers`) and raises `CommanderZoneChoiceRequest(rule 903.9b)` to the **owner**; the 616.1 order stays the
  controller's (INT-18, Q2). Each answer re-runs the pass from the base event rebuilt on live state (I18). `Paused()` covers
  both requests, so every loop remainder, the INT-1 mark and the leave path treat a 903.9b ask like a 616.1 pause. With one
  candidate (903.9b alone) the engine always asks: a "may" is a decision (I8). (3) *More than once (614.5 exception, 616.1f).*
  After the pass, a post-pass repeats while something changes: offer 903.9b if it applies and no stored entry has changed the
  event since it was last offered, then apply the stored entries that haven't applied and now match, in presentation order (as
  D42). Bound: 2n+1 applications for n stored entries; a 256-round guard throws. (4) *Draws.* A commander draw's "yes" turns
  the `CardDrawnEvent` into the library → command move that `RebuildProposed` (the allowlisted construction site, I6/I23)
  builds for it; the resume runs the move's follow-ups, not the draw triggers. (5) *Leaving.* A pending 903.9b answer re-runs
  the staged pass after a leave: a subject that left with its owner rebuilds as nothing (D52), and the same owner asked about
  the same object keeps the request id (B6). Ablations (CzAblation): `ControllerAnswers`, `NoDrawCandidate`,
  `ReofferWithoutChange`, `ReturnOnce`; loader `TestAllowReservedReplacementIndex`. **Declared approximations:** (a) ruling
  4a1c595 Q3: a draw redirected to the command zone is a replaced draw (121.6): no "drew a card" fact, no draw triggers, no
  draw count (no source settles it); (b) Q5: after a "no", 903.9b is offered again only once a later replacement has changed
  the event again (903.9b "may apply more than once", 616.1f "now applicable"; no source settles it); (c) the post-pass also
  lets a stored entry that became applicable after a later one apply (616.1f), for commander events only; other events keep
  the single pass.
- 2026-11-29 (0.3.25, computed amounts, ruling 9571415) — **D57.** (1) *One reader.* `Amounts.cs` reads every computed amount:
  `count` (permanents matching `of`, `times` each), `greatest` / `total` (a `stat` among them), `statOf` (`stat` of the
  `source` or the `target`). A counted cost amount is the same reading: `per` is `count` (times the mana amount) and
  `totalManaValue` is `total` of `manaValue`; `Costs.AmountOf` calls `Amounts.Count` / `Amounts.TotalManaValue`, and the
  selector rules are shared (position `effectCount`; manifest `countFields` / `countOf` on each counted kind are the cost
  modifier's `CostCountFields`). So a count means the same thing everywhere. (2) *When.* 608.2h: the engine reads the amount
  as the effect is applied — the spell's switch, the trigger's branch, `RunAbilityEffect` for each effect of a list (a later
  effect reads its own after the earlier ones happened) — and every remainder (`DamageSetRemainder`, `LifeSetRemainder`,
  `DamagePlayersTail`) carries the number, so a pause or a mid-resolution change never re-reads it. 107.1b: a negative result
  is 0; a 0 deals, loses or gains nothing (the damage and loss helpers now run their tail on 0; a gain of 0 is no event).
  (3) *Which object.* A referenced object still on the battlefield (the same object, 400.7) gives its characteristics now
  (layers included); a spell's own `source` is its card; an object that left gives the `LastKnown` of its latest logged move
  (`LastKnownFromLog`; a dies trigger and a sacrificed source alike). (4) *Data.* The reducer moves a computed amount to
  `computedAmounts.<slot>` with a placeholder in the slot; the loader attaches it (`EffectAmount`, `TriggerDef.Amount`,
  `AbilityEffect.Amount`/`PowerAmount`/`ToughnessAmount`); it rides the queued trigger, the stack item and the delayed trigger
  (null-omitted, so every existing log keeps its bytes). (5) *Versions (I13).* v0.18 implements `count`/`statOf` (defined
  since v0.6; `supportedSince`) and adds `greatest`/`total` (`since`) and pump's amount (`amountObjectSince`); a v0.6–v0.17
  file keeps its verdict and cause (the compiler fixture's verdicts are unchanged). Effect position only (`implementedPositions`);
  slots per `computedSlots`, owners per `computedOwners`; `statOf` `of: target` needs a targeted effect (Constraint);
  `triggerObject` is Unimplemented by name. Ablations (`Amounts.TestAblation`): `NoFloor`, `NoLastKnown`, `RecountEachRecipient`.
  **Declared approximation:** a referenced card in a hand is read from its printed characteristics (608.2h speaks of public
  zones; no card in the pools reads a hand card's stat).
- 2026-11-29 (0.3.26, commander trigger events, ruling 684f7ce) — **D58.** (1) *Several events, one ability.* A trigger's events
  are its `Event` plus `OrOn` (v0.19 `trigger.orOn`, object events only); every detection site asks `TriggerDef.On(e)` instead of
  comparing `Event`, so a new event joins an ability without a new path. One occurrence triggers an ability at most once: the
  zone-change path takes the first of its events that the move matches (an ability with `dies` and `leavesBattlefield` triggers
  once when the creature dies); a pair that one damage event could match twice (`dealsDamage` with `isDealtDamage`) is a named
  Constraint. Repeats in `orOn` collapse. (2) *New events.* `blocks` / `becomesBlocked` are detected from the logged
  `BlockersDeclaredEvent` right after it commits (`DetectBlockTriggers`: one per distinct blocker, one per distinct blocked
  attacker, live characteristics, 509.3f); `isDealtDamage` joins the damage group (`DetectDealtDamage`: one per recipient per
  group, so one per combat damage step, INT-4/INT-5; only damage that was dealt is a member, so prevention triggers nothing).
  Self abilities and watchers (a selector over the blockers / attackers / recipients; `watcherSource.events`) alike. (3) *Pump.*
  A triggered `pump` (target `self` only) carries the activated ability's `AbilityEffect` (`TriggerDef.Pump`, riding the queued
  trigger and the stack item, null-omitted so existing logs keep their bytes) and resolves through `RunAbilityEffects` →
  `CreateResolutionEffect`: the one pump path (a source that left is a new object and gets nothing, 400.7; computed amounts as
  in D57). (4) *Bushido.* A keyword expansion (`keywordExpansions.bushido`, placeholder `$n`), so the keyword *is* the triggered
  ability (702.45a) and two instances are two abilities (702.45b); the checker and the oracle expand it only in a v0.19 file.
  (5) *Versions (I13).* The events and `bushido` are `valuesSince` 0.19, `orOn` and `n` are `since` 0.19, and a triggered `pump`
  is `effectsSince` 0.19 (new per-ability-kind manifest key: the node is Slot in a triggered ability before it, as it was), so a
  v0.6–v0.18 file keeps its verdict and cause. Found in verification: the tables over-promised a `firstMainPhase` trigger with a
  permanent watcher source (the loader rejected it); constraint `watcherSourceNeedsWatcherEvent` now lists `firstMainPhase`.
- 2026-12-03 (0.3.27, tokens from triggers, ruling 708cf4d) — **D59.** (1) *Token abilities (111.3).* `createToken.abilities`
  (v0.20) holds the same ability list a card has. The checker judges each with the card's `Ability()` walker (field type
  `abilities`), so one vocabulary and one set of tables. The loader builds the token as a v0.6 card object (name, types,
  subtypes, P/T, keywords, colour indicator, abilities) and parses it with `ParseCardV06`, the D2 predefined-token path. A token
  the loader can't parse rejects the creating effect with the token's reason. The reducer leaves the nested list raw (it is
  reduced when the token parses), and `NonStringEnumField` skips it. (2) *Triggered createToken.* `TriggerDef.TokenId` rides the
  queued trigger and the stack item (null-omitted, so old logs keep their bytes). It resolves through `CreateTokens`, the one
  token path (I19: a sink), with the count read on resolution (D57). (3) *Sacrifice (701.21a).* A new effect `sacrifice`
  (`CardEffect.Sacrifice`), triggered and `self` only. It moves the source if it is still on the battlefield under the ability's
  controller (400.7, I23), through `ContinueMoves` (routed, I6; an existing pause shape, no new staging). A chosen sacrifice
  ("sacrifice a creature") is O-29. (4) *Versions (I13).* `sacrifice` is a node `since` 0.20, `abilities` a slot `since` 0.20, and
  a triggered `createToken` was already legal but Unimplemented. A new per-kind manifest key `effectsImplementedSince` keeps that
  verdict and cause for v0.6–v0.19 files (beside 0.3.26's `effectsSince`, which keeps Slot).
- 2026-12-03 (0.3.28, targets for triggered abilities, ruling 55a36c4, walkthrough 2026-12-03 §B) — **D60.** (1) *When (603.3d).*
  A queued trigger whose effect names a chosen target (`TargetSpec`, the target selector's JSON on the trigger) gets it as it is put
  on the stack, after the APNAP order (603.3b) is fixed: no legal target removes it (`TriggerDroppedEvent`, logged); one is that
  one, not asked (as a single discard set or mana allocation is not); several pause on an `AbilityTargetsRequest` with `TriggerId`
  (the activated request's shape, one answer path), with the order's remainder staged. Leave re-stages it from state. The chosen
  targets are on `TriggerPlacedEvent` (I8). (2) *Resolution (608.2b).* The target is checked again against the trigger's own
  selector, not the card's spell targeting; illegal → it does nothing (`Fizzle`). (3) *Attach (701.3a–c, 301.5c).* A triggered
  `attach` attaches its chosen target to the source through `ResolveAttach` (I20), if the source is still that permanent (400.7);
  already attached does nothing (701.3b). (4) *`stats`.* The selector field was vocabulary only until now; `Selectors.Matches`
  evaluates it on a view carrying mana value, power and toughness (I21). (5) *Versions (I13).* Manifest key `triggerTarget`
  (positions, kinds, shape, fields, since 0.21, `implements`: in a triggered ability `attach` is implemented only with such a
  target as its `attachment`; living weapon's "attach this to it" stays Unimplemented); selector `positionsSince` (mode, stats at
  attachment). v0.6–v0.20 verdicts and causes unchanged.
- 2026-12-03 (0.3.29, "you may", ruling 55a36c4 slice 4b, walkthrough 2026-12-03 §A with changes 1–3) — **D61.** (1) *The
  decision (603.5, 608.2c, 608.2d).* An effect flagged `optional` asks the ability's controller (113.7a) as the effect is
  reached on resolution: `OptionalEffectRequest(SourceStackId, EffectIndex, Description)` / `OptionalEffectResponse(Use)`, one
  type for every optional effect (`CommanderZoneChoiceRequest` stays separate, A4). Nothing of the effect has happened while it
  is pending; the answer is a `DecisionLoggedEvent` (I8), a "no" included, and the skipped effect commits nothing, so replay needs
  no special case. Staging `_optional` (`EngineOptional.cs`): a trigger's "yes" re-enters `ResolveTop` (I18: it reads live
  state then); an activated list continues at the next effect. (2) *Targets first (ruling change 1, 608.2b).* An ability whose
  targets are all illegal on resolution does nothing, so nothing is asked; the target recheck runs before the question.
  (3) *"If you do" (608.2c, ruling change 3).* `ifYouDid` goes on every effect of the "if you do" sentence and runs only if the
  last optional effect before it was performed (`AbilityRun.LastOptionalDeclined`). Constraint `ifYouDidNeedsEarlierOptional`:
  each `ifYouDid` effect needs an earlier `optional` effect in the same ability. **Open (O-31):** "if you don't" is not covered.
  (4) *Scope.* Triggered abilities still run one effect (the walkthrough's multi-effect runner for triggers is not built), so
  `ifYouDid` is implemented in activated abilities only and `optional` in triggered and activated; spells: Unimplemented
  (manifest `optionalEffects`). (5) *Leave.* If the asker leaves while asked, the effect is not performed: a trigger left the
  stack with them (800.4a); an activated list runs on without it (INT-11). (6) **Declared approximation (ruling change 1):** the
  question is asked even when the effect would do nothing (no token can be made, the Equipment is already attached). Asking is
  harmless and logged; no source settles whether a player is asked then. (7) *Versions (I13).* The flags are slots `since`
  0.22 on every effect node; a v0.6–v0.21 file keeps its verdicts (the fields are Structure there).
- 2026-12-04 (0.3.30, rolling dice, ruling 348cdd9) — **D62.** (1) *A roll is a fact (706, I8).* `RollDiceNow` draws each die from
  the seeded stream (`NextInt(sides)+1`) and appends one `DiceRolledEvent(PlayerIndex, Sides, Results, NewRngS)`; replay reads the
  log and never draws. Applying it only restores the RNG state (I4). Natural result only: modifiers (706.2) and results tables
  (706.3) are O-32. (2) *Once per instruction.* `DetectRollTriggers` runs once per `DiceRolledEvent`, so "roll two d6" fires
  "whenever you roll one or more dice" once. (3) *Triggered roll.* A triggered ability carries one effect; the roll is an
  `AbilityEffect(RollDice, count, Sides)` in the stack item's `Pump` slot and runs through `RunAbilityEffects`, so activated and
  triggered rolls share one path. (4) *Version gating (I13).* "damage to self" in a trigger exists since 0.23 via the new
  `TriggerShapesSince`, kept out of the legacy `triggerShapes`, so every older file keeps its verdict and cause; the manifest
  oracle applies the same table. (5) *Fuzz.* Dice cards live only in seed % 8 == 6 and draw no random numbers while building decks.
- 2026-12-04 (0.3.31, prevention by origin, ruling 767b7d2) — **D63.** (1) *One rule, origin decides (615.1a, 615.7, 615.10).*
  `ReplacementEngine.CountsDown(e)`: only an entry made by `CreateSpellShields` (ControllerIndex >= 0) with a numeric amount is a
  shield (counted, `NewRemaining`, retired at 0). A permanent's entry (`DetectReplacementEntry`, any duration) prevents up to its
  amount in each event and logs no remaining amount. Existing v0.23 files keep their verdicts; their outcomes change (level-1 fix,
  no schema change; I13 is about the schema). (2) *"all"* is a flag on the entry (`PreventAll`, omitted when false), never a big
  number, never counted. (3) *The gate.* `WhileTurn` on the entry (omitted when null); `GateHolds` -> `ReplacementHolds` ->
  `EffectHooks.TurnHolds(whose, controller)`, the controller being `ControllerOf` (I23), on the state the pass sees (615.1).
  `turn` is not built elsewhere: the walkthrough's "the condition the engine already uses for activateIf" was wrong (it was
  vocabulary only, not implemented); statics/activateIf/interveningIf stay open. The loader allows the gate on damage only.
  (4) *Zero-amount events stay committed* (the fact plus its applications); every consumer reads the amount (120.8, 615.6).
- 2026-12-05 (0.3.32, the player surface, rulings f6a4b8c and f6653ff) — **D64.** (1) *Where hidden information is enforced.*
  Not in state (state holds every card, I8 needs it) but at the surface: `PlayerApi.cs`. A player program is given only a
  `PlayerSeat`; `ViewFor`, `PendingFor`, `SubmitDecision`, `Pending` and `Log` are runner-only, because the first three take any
  seat number and the last two carry other seats' information. The proof is a test, not a type: the non-interference test permutes
  the hidden cards and compares views, rejection reasons and card-facts answers byte for byte. (2) *Read-only, never logged.* Views,
  card facts, `Payable`, `Affordable` and `ManaPlan` are computed from live state on demand (I10); the `AvailableAction` fields are
  `[JsonIgnore]` init properties (requests are logged inside `DecisionLoggedEvent`). The activations offered only with a plan are
  the one thing that reaches the log: as entries of the logged priority request (their flags do not); the fuzz bot skips them, so
  every game plays as before. (3) *The plan* uses only offered mana abilities whose cost is exactly {T} (a fixed, documented rule;
  exact feasibility by Hall's condition), never the ability's own source when the ability taps or sacrifices it. (4) *Rejections*
  for an action not on offer check `VisibleTo` before any lookup and give one message for every hidden id. (5) *Card facts* answer
  only for definitions the seat may know (own decklist and commanders, its view, its request), so they cannot tell a bot what is
  in an opponent's deck. (6) *Internal back doors* (`State`, `Test*`, staged accessors): `InternalsVisibleTo` keeps the tests;
  `Costs`, `RebuildFromLog`, `GameSerialization` stay public, not on the surface. (7) *Line endings:* `LogToJson` writes `\n`.
- 2026-12-05 (0.3.33, multi-type cards, ruling 5d9d7e3, walkthrough 2026-12-05-multi-type) — **D65.** (1) *No main type.* CR 300.2
  gives an object every aspect of each of its types, so the engine keeps no "kind": `CardKind` and `CardDefinition.Kind` are removed
  (engine-internal, PLAYER_API.md §1) and `IsLand`/`IsCreature`/`IsArtifact`/`IsEnchantment`/`IsInstant`/`IsSpell` read the printed
  `Types` list, which the loader always fills. Printed predicates are for loading, casting and playing a card (305.9 reads "has
  Land"); everything about a permanent reads `EffectHooks.DerivedTypes` (I10, I21), as before. (2) *One table for what loads.* Any
  non-empty set of Artifact, Creature, Enchantment, Land (a type written twice counts once); Instant and Sorcery alone. The pre-0.6 loader, the v0.6
  checker and the manifest key all read `DslVocabulary` (I12). No schema cut: `types` was already a list (I13; ruling R1). (3) *302.6
  on the mana path.* A land's {T} mana ability checks the derived creature status and summoning sickness in one place
  (`ManaTapSick`, used by `ActivateMana` and the priority offers; `Affordable` builds on the offers). Gaps kept by name: Kindred,
  multi-type tokens, 205.1a's set form (O-38), reconfigure.
- 2026-12-05 (0.3.33, .NET 10, no version cut, user decision in the project thread) — **D66.** .NET 8 reached end of support, so every project
  (`src/MtgEngine`, `src/MtgEngine.Tests`, `tools/single-assembly`) and CI (`setup-dotnet` 10.0.x) move to `net10.0`, the
  current LTS; .NET 11 is not LTS. No code change: gate 1, the 1000-game fuzz, the replay checks and `capabilities` are the
  evidence that behaviour is identical (I1, I8, I12). `LangVersion latest` now means C# 14; nothing in the code needed it.
  Released `dist/` folders are not rebuilt (they stay .NET 8 binaries). Any `dist/` built from now on needs a .NET 10 host,
  so Play must move to .NET 10 before it takes the next engine DLL.
- 2026-12-10 (0.3.34, mana abilities while paying, ruling 84d2701, walkthrough 2026-12-10-mana-during-payment) — **D68.** (1) *Order.*
  601.2c targets, 601.2f the locked total, 601.2g mana abilities, 601.2h payment (602.2b for activations). The engine used to need
  the mana floating before the announcement, and an activation offered only targets the pool already paid for: Dwarven Mauler made
  Basilisk Collar's equip "already paid", so Dáin was never offered (user playtest 2026-12-10). (2) *The request.* When the pool
  can't pay the locked total, `ManaSourcesRequest` lists every way of using each of the payer's {T}-only mana sources (the
  `Affordable` sources: the priority offer's legality, 302.6, 602.5b; colour pre-chosen) with the plan rule's suggestion; the
  answer is staged with the cast/activation (state stays frozen between requests) and its facts are committed first in the
  commit, with the events each source's own priority action appends (no new event type, I3–I5). (3) *Declared approximations.*
  An activation offers the legal targets the pool plus those sources pay (general form: every legal target, with 734 reversal,
  now an open item since cancel exists, D75); a mana ability with any cost but {T} and/or sacrificing itself (D75 added the
  sacrifice) is not used while paying (float it first; general form under
  R-7 with convoke/improvise/delve). (4) *Leave.* A leave that takes away an offered or staged source re-asks from live state;
  if nothing pays any more, the cast or activation is reversed (734.1), as when its last target leaves. `Payable`/`Affordable`/
  `ManaPlan` keep their meaning. No triggered mana abilities exist in the engine (605.1b, 605.4a), so none fire here.
- 2026-12-11 (0.3.36, card batch 1, ruling 3e2c7b6, walkthrough 2026-12-11-batch1-equipment-keyword-grants) — **D69.** (1) *Keywords with
  a parameter.* Protection (702.16a), landwalk (702.14a) and a granted ward (702.21a) are reduced to canonical keyword strings at
  read time and live on the keyword channel, so a layer-6 grant, `removeKeyword` and `removeAllAbilities` treat them like any keyword;
  `cant_be_blocked` is a declared non-CR keyword name for the ability "can't be blocked" for the same reason (the manifest says so).
  "Each colour outside your commander's identity" (Commander's Plate) is expanded where keywords are read, for the grant's source's
  controller (INT-21). (2) *One place per part of protection.* Targeting: `WhyUntargetable` (spells, activated and triggered
  abilities, equip; also shroud and hexproof, the latter on the permanent's derived controller, I23); attaching: `LegalEquipHost`
  and 704.5n; blocking: `WhyCantBlock` (with `cant_be_blocked` and landwalk); damage: a rules-made prevention entry per protected
  permanent in `ReplacementEngine` (I11; ids negative, never logged as created). A source's colours are its current colours; for a
  source that has left its zone, its printed colours (declared approximation, **O-42**, same class as O-41). (3) *Ward instances.*
  Granted and printed ward are summed into one cost at targeting (D29 keeps ward a cost). Declared approximation: in real Magic each
  instance triggers (702.21a), so a player who can pay one ward cost but not the sum may still cast the spell (it is cast, then
  countered by the unpaid trigger: cast triggers happen and the card goes to the graveyard); the engine refuses the target. [(3) replaced by D94.]
  (4) *Static conditions.* `while` on a static takes `host` (the Equipment's host matches a selector, printed characteristics),
  `turn` and `controls` with any selector (only on layer 5–7 nodes; a layer-2/4 static is rejected by name, 613.8); "you" is the
  source's controller read at use (109.5), and the owner for a static that works from the graveyard (`zone`, 113.6b; timestamp =
  the move into the graveyard, INT-22). (5) *Granted abilities* (113.10): `grantAbility` is a layer-6 static whose ability is
  judged as a card's and stored on the source's definition (`GrantedAbilities`); the host's effective activated abilities and
  triggers append the granted ones (a later "loses all abilities" removes them by timestamp); a granted {T} ability obeys the
  host's summoning sickness (302.6); the stack item names the grant, so it resolves after the grant ends (113.7a). (6) *Trigger
  subjects.* A blocks/becomesBlocked `partner` is matched at the block event (INT-23); the trigger object and a chosen target can
  be an effect's subject; a triggered pump over a group locks its set at resolution (611.2c). Declared narrowing: a triggered
  ability with two effects is implemented only for "attach it to target creature, that creature gains ..." (O-31 stays open
  for the general form). (7) *Equip qualities* (702.6c): the equip ability's target is "creature you control" ANDed with the
  quality (legendary, a subtype, commander). (8) *F3.* An untargeted activated ability is refused at activation only when the pool
  plus the payer's {T}-only sources can't pay it (601.2g via 602.2b), as a targeted one already was (D68); the priority offer's
  pool-only `Payable` is unchanged.
- 2026-12-11 (0.3.37, card batch 2, ruling 6233943, walkthrough 2026-12-11-batch2-triggers-tokens-counters) — **D70.** (1) *Event
  detection.* `castSpell` (601.2i: the spell as cast, read from `SpellCastEvent`; a copy is never cast, 707.10, so `SpellCopiedEvent`
  triggers nothing), `becomesTapped` (an `ObjectTappedEvent` that taps an untapped permanent; entering tapped is not becoming tapped)
  and `becomesTarget` (601.2i spells, 602.2b activated abilities, 603.3d a trigger's target at placement; `by` is the spell's or
  ability's controller relative to the trigger's controller; each object once per spell or ability) are found in `Append` from the
  event just logged and the state before it, like zone triggers, so replay never detects them. Declared narrowing (ruling §9 Q5):
  a copy's targets and a changed target (retargeting) don't trigger `becomesTarget` (O-44). (2) *Event facts in state.* The event's
  player ("that player": the mover's last-known controller for dies/leaves, 603.10a; the caster; the targeting spell's or ability's
  controller) and amount ("that much": the damage dealt after prevention and replacement, 603.2g, 120.3) are stamped on the queued
  trigger's effect, as the trigger object already was (I7). A damage `source` of `triggerObject` deals the damage with its
  last-known information if it left (608.2h, 113.7a; O-41 unchanged). (3) *Chosen targets of any controller.* addCounters and damage
  in a triggered ability may target a permanent of any controller or a player (`triggerTargetAny`); `TriggerTargetMatches` is
  replaced by one `TriggerTargetLegal` (players and permanents, `WhyUntargetable` for shroud/hexproof/protection, the selector read
  through the full characteristics view) used at placement and on resolution (O-30's second path unified). *Ward* (ruling §9 Q2):
  a warded permanent under another player is offered only if its ward cost (D69 summing) can be paid from the trigger controller's
  pool; it is paid as the trigger is put on the stack (D29 timing). If every legal target of a mandatory trigger is unaffordable,
  the trigger is removed as with no legal target (603.3d). Declared approximation: no mana abilities can be activated during
  placement, so mana not yet in the pool doesn't count (real Magic: the ward trigger would let the player pay later). [Replaced by D94.] (4) *Hone
  counters* (122.1j, INT-25): a counter kind on the object (`HoneCounters`, `CounterChangedEvent.Kind`), not an ability: `LayeredPT`
  adds +1/+0 per hone counter on each Equipment attached to the creature, so "lose all abilities" doesn't remove it and it ends when
  the Equipment moves, leaves or loses the counters. (5) *Intervening-if* (603.4): `controls` with any selector and `atLeast`, and
  the new `is` (this object matches), ride whole and are read when the trigger would be queued, at placement (O-22 unchanged) and
  on resolution; one reader (`TriggerConditionHolds`) through the full characteristics view (I21). (6) *Attachment reads* (H4):
  `attachedBy` reads the attachments' derived types and subtypes through `FullCandidate`, never inside the layer pass (layers 2/4
  never call it); `host` keeps its printed read (O-43 open). (7) *Keyword versions* (ruling §9 Q4): `keywordsSince` gates keyword
  values to a schema MINOR wherever a keyword is named; `shroud` and `cant_be_blocked` are retro-gated at 0.25. (8) *Entry state*:
  "if it entered untapped" is the trigger field `entered` read on the entered permanent after the event (603.6a), not `state` on the
  source (walkthrough §2.5 deviation, one field instead of a selector position).
- 2026-12-12 (0.3.38, card batch 3, rulings 72e517c-batch3 and 41a321a, walkthrough 2026-12-12-batch3-lands-and-entering) — **D71.**
  (1) *One entry-choice path* (614.12a, 614.1c, 707.5): reveal, copy, creature type and colour are each an `EntryChoiceRequest`
  asked of the player the object enters under, at the entry replacement that needs it. The pass returns `Ask` as D56's commander
  choice does; nothing is committed; at resume the pass re-runs from the rebuilt base event and applies the logged answers, with
  options recomputed (a vanished option is a rejection, I15). Outcomes are events only: `CardRevealedEvent` (701.20a), the copy
  through `CopyIntent` into `AppendReplaced` (I6), the chosen value on the moved object. The reveal is asked even when the land would
  enter tapped anyway (ruling 41a321a Q2). (2) *Copy first* (616.1c): an enter-as-copy entry applies before the others, then the
  self entries are synthesised again from the copied definition and applied (616.1f; O-26 closed for entry events). Attachment,
  counters, tapped state and a chosen value are not copied (707.2). (3) *Tokens* (supersedes D41's token rule; ruling 41a321a Q1;
  111.1, 614.12): a token runs the same self-entry path as a card, so a token copy of a creature that "enters with a +1/+1 counter"
  enters with it (O-16 closed). The only predefined token, Treasure (111.10a), has no self entry, so no predefined token changes.
  (4) *Other-scope entries* (614.1d): `scope: "other"` entries are stored entries of a permanent on the battlefield, found by the
  existing active-entry loop; `affected` is evaluated on a pure hypothetical state where the object is on the battlefield under the
  controller it enters under, with the definition it will have after the replacements already applied; rebuilt whenever 616.1f
  re-runs. They apply to tokens (Q7). Only `enterTapped` is an other-scope node. (5) *Chosen values* (614.12a): `ChosenType` and
  `ChosenColor` on the object (JsonIgnore when unset), cleared on leaving (400.7), public in `PermanentView.Chosen`; a selector's
  `{"chosen": ...}` is a placeholder bound to the source's stored value before evaluation (I21); unbound it matches nothing.
  (6) *opponents atLeast* counts opponents still in the game when the entry is decided (800.4a). Rejected: deciding `affected` on
  the state before the move (ablation `OtherOnOldState`, shown failing).
- 2026-12-12 (0.3.38, card batch 3) — **D72.** (1) *Tagged mana* (106.4, 106.6): `ManaPool.Tagged` holds piles
  `(Color, Count, SourceDefinitionId, AbilityIndex, Restricted)` that name their restriction or rider by reference; untagged mana keeps
  the six counts; `Tagged` is JsonIgnore when empty so every existing log is byte-identical. A restricted pile pays only a cast spell
  whose characteristics match at 601.2h, never an ability cost. (2) *Who picks* (601.2h): a payment response may name piles
  (`FromPiles`); when it names none the engine's default order applies (ruling 41a321a Q5): restricted piles legal for this spell,
  then rider piles whose `spentOn` matches this spell, then untagged mana, then other rider piles; the piles spent are written into
  the logged `ManaPoolSetEvent` (I8), so replay never re-decides. (3) *Riders* (Carnelian Orb 2022-06-10): rider mana that pays part
  of a spell that is a matching spell when spent records the grant on the stack item; the permanent gets the keyword until end of
  turn. (4) *Hybrid* (107.4e, 202.2d, 202.3f, 903.4): a hybrid symbol is a pair of halves (a colour or a generic number); each colour
  counts for colour and identity; mana value counts the larger half; payment uses the halves the response names (`HybridAs`) or the
  first payable half in symbol order, logged. Generic reductions reduce only the generic part (118.7a). (5) *Unknown mana symbols*
  (F1): `{R/W}` before 0.27, Phyrexian (107.4f, O-45) and any other unknown symbol are a named `Unimplemented` cause (check-card
  exit 2), never a parse exception. (6) *Fixed point* (106.7): "any colour that [selector] could produce" is a least fixed point over
  the lands it reads (start empty; ablation `GreatestFixedPoint` shown failing). (7) *Legacy triggerShapes* (ruling 41a321a): the
  manifest's top-level `triggerShapes` is derived from `DslVocabulary.TriggerShapes`, the table the pre-0.6 loader's `TryTrigger`
  reads (I12, pinned by `Test_B3_TriggerShapes_LegacyIsTheLoaderTable_V06AddsSince`); `v06.triggerShapes` adds the
  `triggerShapesSince` words. Nothing needs it frozen.
- 2026-12-12 (0.3.38, card batch 3) — **D73.** (1) *Faces* (712): `layout: "dfc"` with `faces: [front, back]` registers two linked
  definitions (`BackFaceId` / `FrontFaceOf`, D46's adventure pattern); the deck names the front. `GameObject.Transformed` chooses the
  printed definition the characteristics view starts from (I10, I21); outside the battlefield and the stack only the front exists
  (712.6a, 400.7). Mana value of a transformed permanent is its front's (712.6d); colour identity is both faces (903.4d); a copy
  copies the face that is up (707.8). (2) *Transform* (701.27a/c/g): `TransformedEvent` flips the object in place; a transform
  ability's stack item records the source's `TransformCount + 1`, and it transforms only if the count still matches. (3) *Attacked
  this turn* (508.1): `GameObject.AttackedTurn`, set from `AttackersDeclaredEvent`, read through `CharView.AttackedThisTurn`.
  Declared: the 0.2.19 golden logs' own declarations now set it, so all eight full state hashes move by that field alone (bisected
  to 80e33c6); gate 3 (ruling 1cad938) compares with `AttackedTurn` zeroed, pins that all eight move, and a later field may join only
  with a DECISIONS entry. (4) *Random* (Metzali): a choice "at random" draws the engine's one seeded RNG and logs the pick (I8).
  (5) *Damage to each*: `eachTarget` and `randomTarget` take `damage` and `destroy` over a permanent selector. (6) *Alias* (ruling
  41a321a Q6): `eachCreatureOpponentsControl` stays as a manifest-marked alias of
  `{"controller":"opponent","mode":"each","of":"permanent","types":["Creature"]}` and is legal wherever that selector is; the
  spell-only special case is removed.
- 2026-12-12 (0.3.39, card text and search names, ruling 72e517c-card-text, review 191d33b) — **D74.** (1) *Display sentences are
  never serialized* (review Q5): every sentence a player reads is a `[JsonIgnore]` init property beside the logged string it
  replaces on screen (`AvailableAction.Payable`'s pattern, 0.3.32). `Purpose` and `AbilityTargetsRequest.Description` stay the
  log's text with their 0.3.38 bytes; a request read back from a log has the sentence null and `CardDefinitions` empty. So no log,
  golden log or fuzz digest moves (digest equal to `d4d8d32`'s, shown in the report), and no switch to old strings is needed.
  `StackItemView.Description` (not logged) uses the menu sentence; a trigger's keeps its name. (2) *One phrase table*: card text,
  menu sentences, target and search sentences are built by `Describe` from the definition (I9, no per-card text); where the engine
  does something other than Oracle the text says what the engine does (ruling Q1a). (3) *Who sees card names*: `CardDefinitions`
  goes only on the searcher's own search, arrange and assign requests, so it reaches no other seat and exists only while that
  request is pending (P2; `SearchNamesTests`). (4) *Reproducible releases* (review Q6): both csproj files set `Deterministic` and
  `IncludeSourceRevisionInInformationalVersion=false`, so the DLL's bytes depend on the code tree and the SDK only; each
  `dist/engine-*-<version>/` folder has `BUILD.txt` (commit, SDK, command, listed in `SHA256SUMS`) and the `dist-check` job
  rebuilds the newest folders from that commit and compares bytes.
- 2026-12-12 (0.3.40, Treasure, refusal and cancel, ruling d4d8d32-treasure-cancel, walkthrough review 0848ff3) — **D75.**
  (1) *Sacrifice sources.* A mana ability whose costs are {T} and/or "sacrifice this" (total zero after modifiers, every effect
  adds mana, at most one colour choice) is a §4 source and a `ManaSourcesRequest` option, marked `Sacrifices` (`[JsonIgnore]`).
  The plan rule orders non-sacrificing sources first, so the leave-out pass drops a sacrifice first and a plan sacrifices only
  when tapping alone can't pay. At commit the sacrifice is a `MoveZone` to the graveyard through the one pre-event hook (I5, I6);
  what it adds is computed before the move and logged after it; a trigger it causes is put on the stack above the spell when a
  player next gets priority (603.3). Narrows D68 (3). (2) *Refusal.* A cast or activation that the pool plus those sources
  can't pay is refused at its start with one message naming the cost, the pool and the sources (I15; nothing staged or logged).
  A cast target whose total can't be paid is refused at the target prompt, which stays open (review Q1). A spell that a
  target-dependent reduction could make cheaper is not refused at its start; its chosen target is checked (review Q2). The engine
  never leaves a payment request pending that its projected pool can't pay (`PaymentGuardForTest`, in `ValidateState`).
  (3) *Cancel.* `DecisionRequest.Cancelable` (`[JsonIgnore]`, review Q3) is true on every request of a staged cast or activation
  before anything is committed; `CancelResponse` (logged, I8) drops the staging and re-asks priority from live state. Backing out
  of a payable cast is a declared digital-play choice, not a CR action: 734.1's result with nothing to reverse. (4) *Fuzz.* The
  random agent now pays with sacrifice sources, so the digest moves; `fuzz-digest - restore-0.3.39` (the ablation switch set to
  0.3.39's behaviour) gives the 0.3.39 digest, shown in the report. The random agent tries other targets after a target
  refusal and cancels when every target is refused.
- 2026-12-17 (0.3.41, combat preview, ruling ENGINE-2026-12-17-combat-preview + credit-rules, review bb8ae06) — **D67.**
  (1) *Sandbox.* `PreviewCombat` and `PreviewBlocks` (PlayerApi 1.5.0) build a second `GameEngine` with a private constructor:
  the real state with every card the asking seat may not see replaced by a placeholder definition (a commander keeps its
  identity, 903.3), a copy of the log, fresh engine memory, and a fixed random stream. Every engine field is classified in
  `SandboxFieldTable` (copied, fresh, staging, scratch); a preview is refused while any staging field is set. The real engine is
  only read (I24). (2) *Driving.* The sandbox plays the proposal to the end of combat with everyone passing; each other question
  takes the first option listed and is named in `Choices` with its rule (review Q2). A trigger whose effect reads a hidden zone or
  a random number (`DslVocabulary.ReadsHiddenOrRandom`) is left out and flagged; a request the sandbox never answers ends the run
  with the `Unexpected` flag, never an exception (review Q3). (3) *Result.* Per creature: power and toughness when damage
  begins, damage dealt and taken per step, dies, left to, removed from combat; per player: life, commander damage, poison,
  would-lose. (4) *Cost.* At 128 previews per bot decision the 1 s p95 target is missed: own turn 0.94 s median, 1.09 s p95 (shipped path);
  next turn 8.9 s median, 10.0 s p95 (engine per-pass cost; report finding F1). (5) *Menace.* `Keywords.BlockMinimums` gives every "can't be blocked except
  by N or more" minimum; `CanBlock`, `MinimumBlockers` and `SubmitDeclareBlockers` enforce it (retires D7). The fuzz digest
  moves at 2 of 1000 games, both first differing at a menace-short block (`menace-diff`); `restore-0.3.40` gives 0.3.40's digest.
- 2026-12-17 (0.3.42, card batch 4, ruling ENGINE-2026-12-17-batch4, walkthrough review 3e69875) — **D76.** (1) *Two stages.*
  120.4b/c: prevention (615), Torbran's `addDamage` and Opal-Eye's `redirectDamage` change the damage event and meet in the 616.1
  order its affected player (or the affected permanent's controller) chooses; after each applied effect the engine re-checks every
  candidate against the modified event and asks again when two or more still apply (616.1e). Worship's `lifeFloor` changes only the
  life loss and applies after the amount is final; it is never offered in an order request. The step loop covers damage events;
  draws, life and zone moves keep D71's single pass, so O-26 is narrowed to those. (2) *"The next time" (review Q1, declared
  interpretation).* Opal-Eye's redirect applies to every damage event of the chosen source in one simultaneous dealing (one combat
  damage step or one resolving instruction; each event carries its dealing), then retires. (3) *Source options (review change 3,
  declared approximation).* `ChooseSourceRequest` offers battlefield permanents, stack spells and command-zone objects in id order;
  objects only "referred to by" an object on the stack or a waiting effect (609.7a) are left out; a graveyard card is never
  offered. (4) *Worship below 1 (review Q2, declared approximation).* If life is already below 1, damage leaves it unchanged; no
  card in the pool can reach that branch, so its test pins only the code path (`Test_B4_Worship_LoseLife_Bypasses` and the floor
  tests). (5) *Fuzz.* The batch-4 cards join the pool on seed % 8 == 5; `restore-0.3.41` (pool and paths) gives 0.3.41's digest.
- 2026-12-17 (0.3.42, card batch 4) — **D77.** (1) *Attack costs (508.1g–h).* After attackers are declared, the total of every
  attack cost (Ghostly Prison's {2} each, Norn's Annex's {W/P} each) is one `AttackCostRequest` naming each attacker's share
  (`AttackerOption.AttackCosts`); the player pays or cancels back to the declaration. A vigilant creature that taps for mana may
  pay (review Q4). (2) *Phyrexian (107.4f).* `{C/P}` is a hybrid symbol whose second half is 2 life; `HybridAs` gains "P". Defaults
  (review change 5): the combat preview's sandbox and the fuzz random agent pay the mana half when the pool can, else life; a real
  seat always gets the choice in `HybridAs`. Hybrid Phyrexian (`{G/U/P}`) stays a named `Unimplemented`, so O-45 is narrowed to it.
- 2026-12-17 (0.3.42, card batch 4) — **D78.** (1) *Extra combat (500.8).* `additionalCombatPhase` logs an
  `ExtraPhaseAddedEvent`, which raises the state's count of extra combats; the turn structure reads it; `firstCombatPhase` reads the phases begun this turn. (2) *Block
  requirements (509.1c).* `mustBlock` logs a
  `BlockRequirementCreatedEvent` and the requirement lives in state (`BlockRequirements`) until the turn ends; `DeclareBlockersRequest` lists them
  (`Requirements`, `Suggested`); a declaration must obey the maximum number possible without breaking a restriction. The maximum is
  found by a bounded search (review Q3); when the bound is reached the greedy path is used and named in `DecisionLoggedEvent.Note`.
  (3) *Can't cast (101.2).* `cantCast` statics (Rule of Law's count of spells cast this turn, counting cast copies 707.12 but not
  707.10 copies; Silence's prohibition until the turn ends, logged by `CastProhibitedEvent`) are checked when a cast is offered and
  when it starts; a can't wins over a permission (Norika). (4) *Myriad (702.116a).* A granted keyword ability; each token is an
  `AttackerAddedEvent` (never declared, so no attack triggers or costs) and is exiled at end of combat. Declared approximations: no
  tokens if the source has left (the CR uses last known information); players only, no planeswalker choice; the tokens are exiled
  one at a time. (5) *Own bug.* The golden pre-0.3.0 replay failed once `SpellsCastThisTurn` and `CombatPhasesThisTurn` were folded
  from old facts; both are zeroed in `WithoutPost0219Fields`.
- 2026-12-18 (0.3.44, E5a) — **D79.** (1) *Step loop.* D76's damage loop is now `ReplacementEngine.StepLoop`, shared by
  `DamageSteps` (then the result stage) and `Steps`: a draw, a life change, or a move whose destination is not the battlefield,
  with no 903.9b context, is replaced one application at a time; each step recomputes what still applies (616.1f), a newly
  applicable replacement is offered (616.2), two or more are a new `ReplacementOrderRequest` for the affected player. The loop
  stops when the event is dropped or substituted; the substituted events get their own pass with 614.5's exclusion (INT-46).
  (2) *Resume.* `Orders` moves to `ReplacementResume`; a resume staged by the loop is `Stepped` and re-runs the loop from the
  rebuilt event with every order so far (I18), also after a leave. Same request text, no API or schema change. (3) *Declared
  limits.* A move that some replacement could send onto the battlefield, and 903.9b events, keep the one-pass path (its
  post-pass applies entry modifications and the commander return). (4) *SBA trap.* A re-ask for a death in an SBA pass re-keys
  the D1 mark to the new request (own bug found by `Test_E5a_Move_SecondOrder_Asked_After_Exile`). (5) `TestRestore0341` removed;
  `TestTriggerConditionIgnored` pinned by a test. Ablations: `TestStepAblation` NoRecheck, NoReask.
- 2026-12-18 (0.3.45, E5b part 1) — **D80.** (1) *Static amounts (613.4c, 604.1).* A `modifyPT` static's `power`/`toughness` may be
  an amount object (schema v0.29, `staticAmountNodes`). The loader keeps its JSON on `StaticDef.Amounts` and the effect entry;
  `LayeredPT` evaluates it at each read in layer 7c (`EffectHooks.StaticAmount`), so a land played later counts at once
  (Blackblade Reforged). Kinds: `count` and the new `keywordValue`. `setPT` still takes an int (a computed set is a CDA, 604.3).
  (2) *Bushido value (declared approximation, Takeno).* No official ruling (review Q2): `keywordValue` adds up every bushido
  instance on the affected creature (702.45b, each triggers separately), read from its effective triggers. (3) *Filtered
  affected.* A static's `affected` may be `{of permanent, mode each, types/subtypes, controller, other, notTypes}` for
  `grantAbility`, `grantKeyword` and `modifyPT` (manifest `filteredAffected`); it rides to the engine as the selector target.
  (4) *Manifest.* `replacementSource` names what `replaces.source` reads (colors since 0.28); `amountSource` is unchanged.
  Ablations: `TestStaticAmountCached`, `TestKeywordValueFirstOnly`.
- 2026-12-18 (0.3.46, E5b part 2) — **D81.** (1) *Effect lists (608.2c).* A spell's `effects` or a triggered ability's
  `effects` may list up to 2 effects (manifest `effectLists`: shapes, `maxEffects`, `spellTargets`); they are lowered to
  `AbilityEffect`s and run in order by `RunAbilityEffects`, the runner activated abilities already use, so there is one runner
  (EngineLists.cs). A spell list is all-or-nothing on its target (608.2b). (2) *If you do / if you don't (118.12, INT-49).*
  `ifYouDid`/`ifYouDidNot` read whether the player chose to do the earlier optional action; one that can't be done when
  reached (sacrificing a source that left, acting on a target that left) is not asked and counts as not done (608.2d).
  (3) *"Its controller" (INT-48).* `ref targetController` is the target's controller as it last existed (608.2h).
  (4) *Trigger object.* `statOf` of the trigger object (LKI) and `grantKeyword` on it from `entersBattlefield` watchers.
  (5) *Count from the event.* A damage trigger's `createToken` count `eventAmount` is the damage stamped on the trigger.
  Ablations: `ListAblation.FirstEffectOnly`, `AskImpossible`, `TargetControllerLive`, `TestAffectedPrintedSubtypes`.
- 2026-12-18 (0.3.47, E6a part 1) — **D82.** *Destroy any permanent type (701.8a, 115.1, 702.12b).* A destroy effect's chosen target
  is named by a word whose selector is a shorthand (`targetPermanent`, `targetArtifact`, `targetEnchantment`); the spell
  (`CardDefinition.TargetType` "permanent" | "artifact" | "enchantment"), the activated ability (it reuses the spell triple) and the
  triggered ability (`TriggerDef.TargetSpec`, resolved in `ResolveB2Effect`) all take legal targets and check them on resolution
  through the one selector. The words are v0.31-only: the checker, the pre-0.6 loader (named refusal) and the manifest oracle
  (`v06.targetWordsSince`) refuse them before it. Ablation: `GameEngine.TestDestroyCreatureOnly`. No per-card code (I9).
- 2026-12-18 (0.3.48, E6a part 2) — **D83.** *Discard as a cost and an effect; choosing permanents (601.2a-i, 701.9, 608.2c).*
  (1) A spell's `additionalCosts` (one `discard`, `count`) is part of the total cost (601.2f). After targets (601.2c) the player
  is asked which cards pay it only when there is more than one set (`AbilityCostChoiceRequest` with `SpellObjectId`, never a
  sentinel ability index); the card being cast is never a candidate (601.2a). `RunCastPay` pays the discards first, one routed
  move each with the rest of the payment as its tail, so a 616.1 order or another pause stages the cast and resumes it (I18);
  then life, mana and the move to the stack. A hand that can't pay is refused at the offer and at the announce with one text
  (I15, 601.2h); cancel before the commit leaves nothing done (734, D75). The card selector of a discard cost is engine data
  (`SpellDiscardSelector`) but the checker and loader refuse it until a card needs it.
  (2) The effect `discard` (701.9a-b, the player chooses) and the triggered `moveZone` of a `chosen` permanent (608.2c, hand only)
  wait on a `DiscardRequest` with `Reason` or the new `ChooseObjectsRequest`; both are staged in one field, `_effectChoice`
  (preview sandbox, leave handling 800.4a, `IsAbilityRequest`), and the options are recomputed at the answer. A trigger moves an
  object only this way: it picks among permanents on the battlefield as it resolves, so D45's 111.8 argument holds.
  (3) O-50: an activation's target request lists every legal target (601.2c); a target whose total the pool and the payer's
  sources can't pay is refused at its choice, as a spell's is; D68 (2) is retired. No per-card code (I9).
- 2026-12-19 (0.3.49, E6a part 3) — **D84.** *Zone returns, blinks and linked exile (400.7, 610.3, 603.7, 601.2c).*
  (1) A graveyard card target (`of: card`, zone graveyard, optional `anyOf`) and "this card from your graveyard to your hand"
  (an activated ability with `zone: graveyard`) are one routed move each (I5, I6), so a replacement or a 616.1 order pauses and
  resumes it (I18). A sacrifice cost of another permanent (`AbilityCosts.SacrificeSelector`) asks `AbilityCostChoiceRequest`
  "sacrifice" when there is more than one candidate. The returned object is new: summoning sick (302.6), counters gone, enters
  once (603.6a). `under: you` uses the effect's controller, `owner` the owner (610.3c).
  (2) "Exile ... until this leaves the battlefield" and "return those cards at the beginning of the next end step" write
  `ExileLinkCreatedEvent` (exiled ids, `under`) and `ExileLinkEndedEvent`; `GameState.ExileLinks` is rebuilt from them (I3, I4),
  never stored on an object (I10). One watcher, `LinkedReturnStep`, runs in the main loop before SBAs: a link whose source is
  gone ends and returns its cards together (610.3d). Declared approximation: CR 610.3 says "immediately" (0.3.50: was miscited as 610.3a, review F3); the step runs at the
  next loop pass, before any player gets priority, so no player can act in between. The delayed return is a delayed trigger
  (`CardEffect.ReturnLinked`, 603.7a-b, I7) that names its link. A source gone before the exile trigger resolves exiles nothing
  (610.3b); a card no longer in exile (a token 111.8, a copy I17, or a card moved by another effect, 400.7) does not return.
  (3) "Any number of target creatures you control" (601.2c, 115.1d) is selector `quantity {kind: upTo}` without `n`:
  `TargetSelectionRequest.Min`/`Max` (PlayerApi 1.8.0); each target is rechecked and the spell fizzles only when it had targets
  and all are illegal (608.2b). A returned Aura keeps today's behaviour (O-1, O-47). No per-card code (I9).
- 2026-12-19 (0.3.50, E6a part 4) — **D85.** *Scry (701.22) and two simultaneity fixes (610.3d, 603.10a).*
  (1) Effect node `scry` (`count`, an amount; player `you`) runs through the one effect runner, in spell and triggered effect lists
  and as a triggered ability's one effect (a list of one). It reads the top min(N, library) cards (609.3) and asks one
  `ScryRequest` (PlayerApi 1.9.0), staged in the shared `_effectChoice` field (D83), answered with Top and Bottom lists that name
  each card once (I15 otherwise); the answer is checked against the live library (I18). The result is one `LibraryScriedEvent`
  (top list, bottom list; the applier reorders, nothing changes zone, I3-I5). Scry 0 logs nothing and asks nothing (701.22b); an
  empty library logs the scry with empty lists and asks nothing (701.22d). Hidden: only the scrier's seat gets the request and its
  card facts (I24, P2); a preview leaves a scry trigger out (`ReadsHiddenOrRandom`) and answers a resolving spell's scry with
  "all stay on top". 701.22c (several players at once) is refused by name.
  (2) Review F1: every exile link whose source is gone at one pass of `LinkedReturnStep` ended in the same event (the loop runs
  between events), so all their cards return in one simultaneous move batch. Review F2: a blink's exile of two or more targets is
  one trigger group ("exile", look-back at the state before the first left, as `destroyAll`), so leaves-the-battlefield
  abilities see each other leave (603.10a). No per-card code (I9).
- 2026-12-19 (0.3.51, E6b) — **D86.** *Dice results tables (706.3) and spell effects until end of turn.*
  (1) `rollDice` may carry `results` (rows `min`, `max` or none for "N+", `effects`). After the roll, the runner reads the result from
  the logged `DiceRolledEvent` (706.2; the run remembers the roll's Seq) and puts the matching row's effects in front of the rest of
  the list in the same `AbilityEffectsTail`: one tail, so a pause inside the row (a "you may", a replacement) resumes with that row,
  computed fresh (I18), and no player gets priority in between (706.3b). No row: nothing extra. Rows take untargeted list shapes
  only; nested rolls (706.3c), activated tables, tables over several dice and result modifiers (706.2b) are refused by name.
  Amount `diceResult` ("the result") needs a roll of one die before it. (2) A spell's or trigger's `pump` / `grantKeyword` / `untap`
  on its target, the trigger object or a group (`mode: each`, locked when the effect begins, 611.2c) go through
  `CreateResolutionEffect` (one entry per keyword, each its own Seq, 613.7b); cleanup ends them (514.2). (3) An effect's own `if`
  (`is` of the target, `compare` atLeast) is read as the effect is reached (608.2c). Declared limits: lists of up to 3 effects, one
  target shared by the list's effects. No per-card code (I9).
- 2026-12-23 (0.3.53, E7a) — **D87.** *Triggers and abilities that do one more thing.*
  (1) A triggered ability keeps at most one chosen target, its `TargetSpec`: chosen as the trigger goes on the stack (603.3d), checked
  again once before anything resolves (608.2b: illegal means the whole list does nothing). A listed `pump`, `grantKeyword`, `tap`,
  `addCounters` or `damage` whose selector is a target has the list word `target` and reads that one target; a single such effect is a
  list of one. (2) A triggered `attach` may name the trigger object (400.7: only while it is that same permanent) as the host or as the
  attachment. If the attach can't be made at resolution (gone, not a creature, protection, already there: 701.3b, 301.5c), nobody is asked.
  (3) An activated effect's target creature may carry more of the selector (`TargetQuality`); "another" reads the source object. It is
  chosen before costs are paid (602.2b), so a sacrificed source was never a legal target. (4) A spell list's `search` by the target's
  controller uses the existing search staging with that player as searcher (608.2h: last-known controller); only that seat gets the
  "may" and the search request; declining does not shuffle. Declared limits: one chosen target per list; +1/+1 counters only in a
  list; `destroy` on a general chosen target not in lists; that search only in a spell list after an effect on its permanent target.
  No per-card code (I9).
- 2026-12-23 (0.3.54, E7b) — **D88.** *The chosen type, counters and counted bonuses.*
  (1) `{"chosen":"creatureType"}` in a static's affected group or a cast trigger's source is bound from that ability's source each time it is
  read (607.2d, `Selectors.BindChosen`), so two banners each use their own; no choice made matches nothing. (2) A counter is a marker (122.1):
  any name without a rule of its own is data in `GameObject.Counters` (ordered by name, null when empty, so older logs keep their bytes),
  gone with the object (122.2, 400.7). Names the rules give a meaning (stun, shield, keyword counters, a player's counters) are refused by
  name (`NamedCounters.Ruled`) until their rule is built; +1/+1 and hone keep their own fields. (3) `countersOn`, `attachedTo` and
  `sharesType` are amounts of a static `modifyPT`, read live in layer 7c (611.3a, 613.4c); they read only layers 2-6, so no 613.8 loop.
  (4) `removeKeyword` fixes its group on resolution (611.2c) and adds one layer-6 entry per keyword; one gained later stays (613.7).
  (5) `orCopied` lets a cast trigger also see a spell copied onto the stack, once per copy (707.10, 603.2c). Declared limits: named counters
  are put by triggered abilities only; `removeKeyword` on a group in activated abilities only; in triggers the chosen type only on
  `castSpell`; the Aura half of `attachedTo` is untested with a real Aura (O-10); no card text for "as this enters, choose
  a creature type" (older than this slice). No per-card code (I9).
- 2026-12-23 (0.3.55, E8a) — **D89.** *Storied, enchanted-or-equipped, and three permissions.*
  (1) The enduring story (702.195) is `PlayerState.HasEnduringStory`, set by `EnduringStoryEvent` and never cleared. `CheckStory` asks after
  each committed event or closed simultaneous group, before that event's triggers and before state-based actions (702.195c); replay reads
  the event. (2) `enduringStory` is a `while` condition read from the source's controller; `attackCost` and `extraTrigger` take it alone.
  (3) A static's group may ask `anyTypes`, `token` and `attachedBy`, read live from layers 2-4 and the stored attachments (613.4c).
  (4) "Return it to its owner's hand" on a dies trigger follows the move that killed it and finds the card only while it is still in that
  graveyard (400.7e, 603.10a). (5) Sacrifice N asks one permanent at a time instead of listing sets, and pays all in one event (601.2h).
  (6) `extraTrigger` (603.2d) queues further instances through the same `QueueTrigger`, each with its own targets; in a simultaneous event
  they are counted when it closes; leaves triggers look back (603.10a); delayed and reflexive triggers never. A doubled ward is one cost
  paid twice over (D29) [two triggers, each paid by itself, since D94]. (7) `castAsThoughFlash` (601.3b) and `HasLandPlayLeft` (305.2) are single readers for offer and check. Declared
  limits: the player view shows a ward's plain cost when it is charged twice; cards returned from exile together are seen one at a time by
  "another enters" triggers; the manifest allows a triggered +1/+1 counter on a player with card types, which the loader refuses; a sacrifice
  count above 1 must be the ability's only cost; `castAsThoughFlash` has no `while`; the card that died returns only to hand. No per-card code (I9).
- 2026-12-23 (0.3.56, E8b) — **D90.** *Look at the top cards, pay as it resolves, choose a colour or type.*
  Walkthrough `docs/walkthroughs/2026-12-23-e8b-library-payment-colour.md`. (1) `lookTop`, `choose`, `pay` and the put-back stage in
  `_effectChoice` with the following effects as tail; the answer is checked against live state (I18). (2) `LibraryBottomedEvent` states the
  random order and the new RNG state (I8); it is not a shuffle (701.24a) and no view shows it. (3) `pay` is optional, fixed mana, once per list:
  not offered when it can't be paid (118.3, INT-49), nothing committed before the last answer, then sources, pool and the rest in order.
  (4) "If you do" reads the choice; "when you do" queues one reflexive trigger (603.12a, I7) through `QueueReflexive`, which an extra-trigger
  permission never doubles (603.2d). (5) A word from `choose` binds to later effects of the same list; without one, `{"chosen": ...}` reads the
  source's entry choice, from its logged entry event when the source is gone (607.2d, 608.2h); both of one kind on a card are refused.
  (6) Life gain is one event per committed raise and per lifelink source (119.9, 702.15e). (7) A preview never asks and never reads the library:
  a trigger with a look is left out and flagged. Declared limits: one card taken; `top` and `topOrGraveyard` with one looked-at card only; `pay`
  is mana only; "when you do" is one attach of the source to the trigger object; the reveal is in the log but in no view (O-46). No per-card code (I9).
- 2026-12-23 (0.3.57, E9a) — **D91.** *Equip and casting costs.*
  Walkthrough `docs/walkthroughs/2026-12-23-e9a-equip-casting-costs.md`. (1) `AlternativeCostRequest` is the first question of an activation or a
  cast (601.2b, 602.2b), staged, cancelable, one answer (118.9a). {0} replaces the printed cost only: tax, increases, reductions and ward still
  apply (118.9d), and the mana value does not change (118.9c). Offers read the cheapest permitted way. (2) `PlayerState.EquipsThisTurn` is folded
  from `AbilityActivatedEvent.Equip` (I3, I4), so a rejected, cancelled or previewed activation never counts, and equips made before the permission
  arrived do (INT-55). An equip is `Keyword == "equip"`; one written out as an activated ability would escape it and is refused from v0.40.
  (3) `equipAtInstantSpeed` lifts the sorcery-timing gate only. (4) A leaves-graveyard trigger reads watchers and cards from the state before
  the event (603.10a), one trigger per event (603.2c). (5) `limit: oncePerTurn` caps the number of triggers after `extraTrigger` is counted
  (603.2d, INT-56), kept per object in `ActivationsThisTurn`. Declared limits: no alternative cost but {0} with a commander; `limit` on a printed
  "whenever a permanent enters" ability only; no engine effect moves several cards out of a graveyard at once, so that batch is tested by a hook;
  granted equip to Equipment only; name mode sees only your own commander (O-24). No per-card code (I9).
- 2026-12-23 (0.3.58, E9b) — **D92.** *Triggers, targets and mass effects.*
  Walkthrough `docs/walkthroughs/2026-12-23-e9b-triggers-mass-effects.md`. (1) A group `destroy` in a trigger moves its victims in one trigger
  group (603.10a); `destroyedThisWay` counts this run's own victims whose committed move the ability caused, wherever they went (608.2h).
  (2) "For each opponent" is one optional target per living opponent, stored with the seat it was chosen for (`TargetPlayers`) and rechecked
  against it (608.2b). (3) "When you do" cites the counter event that was committed (603.12a); no counter, no second ability. The defending
  player is stamped as that ability triggers (508.5). "Power less than this creature's" is bound to a number from derived or last known power,
  as the target is chosen and again on resolution. (4) "That player sacrifices" asks the damage source's controller as it resolves (701.21a).
  (5) Oathkeeper: the return judges the card in the graveyard as it resolves; the exile acts only on the same object still on the battlefield
  (400.7). (6) Proliferate reads every count before its first event; state-based actions follow the last (704.3); 704.5a and 704.5c are one check.
  Declared limits: ward on a trigger keeps D70's shortcut (paid from floating mana as the trigger is put on the stack; a target whose ward can't
  be paid isn't offered), which differs from 702.21a and is queued as its own slice [built, D94]; myriad makes no copies once its source left the
  battlefield (D78; the rules copy it from last known information, 608.2h, 702.116a; pinned by a test); poison is the only player counter
  and no card gives the first one; planeswalkers and changelings are refused by name. No per-card code (I9).
- 2026-12-24 (0.3.59, E10) — **D93.** *Mana, dice and counted amounts.*
  No walkthrough, as ruled. (1) `AbilityShapes`: a pattern over an ability's whole effect list, with tokens for the free parts, published as
  manifest `abilityShapes`; the checker, the reducer, the loader and the oracle read the same table. `EventReferences` (manifest
  `eventReferences`): `eventAmount` only on `dealsDamage`, `isDealtDamage`, `rollsDice`; `triggerObject` only on events with an object. Before,
  such a trigger loaded and did 1 or nothing. (2) The amount is stamped on the trigger as it is queued (I7). (3) Kept mana (500.5) is a
  `ManaPile` with `Kept`; it is spent after mana that would be lost. (4) Exert (701.43a) records who exerted it; the untap step event names the
  permanents that untap or stay, and asks the derived controller (I23). (5) A counted mana ability is counted while a payment is planned; a die in
  a mana ability is rolled only as the ability is really used (605.3b), and what the roll triggers waits for priority (603.3). (6) A whole hand is
  discarded as one group; "this way" is the number discarded, wherever the cards went. (7) A counted attack tax is worked out and locked in at the
  declaration (508.1h). Speed: the storied check first asks whether any permanent could be storied, and the controller is read without building the
  type lists. Declared limits: the shapes are taken only as listed; no replacement effect doubles counters yet, so 701.10e's second sentence has no
  test; planeswalkers aren't built, so "or planeswalkers you control" (Sphere of Safety) has nothing to act on. No per-card code (I9).
- 2026-12-24 (0.3.60) — **D94.** *Ward as a triggered ability.*
  Walkthrough: mtg-reviewer `notes/ward-walkthrough.md`. Replaces the ward parts of D29, D69, D70 and D92: ward is no part of any total, no target is
  refused or left out for it, and nothing is paid as a target is chosen. (1) As a spell is cast, an ability is activated, a triggered ability is put on the
  stack or a spell is copied, each instance of ward of each targeted permanent an opponent controls (derived controller, I23) queues one trigger
  (`QueueWards`, 702.21a, 603.2c). One grant is one instance; equal grants are not merged. The cost, the payer and the stack id of what it counters are
  stamped then (I7), so the permanent losing ward or leaving changes nothing (113.7a). (2) `AbilityEffect.Unless`: "[effect] unless that player pays
  [cost]" (118.12a) asks that player, never the ability's controller, through the payment on resolution of D90; not paid, or not payable (118.3), the
  effect runs. (3) Countering is by stack id (701.6a), a spell by the routed move (616.1), an ability or a copy just ceases (707.10a). (4) A leave while it is
  asked or paid: the payer hasn't paid (800.4f); with the ability's controller the ability is gone and nothing happens (800.4a); a payment whose
  sacrifice already waits on a replacement choice is finished. (5) A copy's targets become targets (INT-59), for `becomesTarget` too; closes that half of
  O-44. (6) `trigger.nth` counts the caster's matching spells of the whole turn from `PlayerState.SpellIdsCastThisTurn`, kept by `SpellCastEvent`.
  Declared approximations: (a) nothing is asked when the spell or ability is already gone as ward resolves (118.12a would still let the player pay, for
  nothing); approved by the user, 2026-12-24, **for ward costs of plain mana only: any other ward cost must be asked**, and `RunUnless` does; (b) ward is
  read when the spell has been cast or the ability activated, not at the moment its target is chosen (601.2c), which differs only if paying the cost
  gives or takes ward. A ward cost other than mana and two printed wards on one card stay refused by name. No per-card code (I9).
- 2026-12-24 (0.3.61) — **D95.** *Modes on spells and activated abilities, gift a card.*
  Walkthrough: mtg-reviewer `rulings/engine/ENGINE-2026-12-24-modes-walkthrough.md`. (1) `ModesShape.Of` splits a card with `modes` (its spell, or one activated
  ability) or a `gift` into one ordinary card per mode; the checker and the loader judge each as they judge any card, and `Join` puts them together
  (`CardDefinition.Modal`, `ActivatedDef.Modal`). No mode has a rule of its own, so whatever a whole spell can do a mode can do. (2) The order of questions is modes,
  way to pay, gift, targets mode by mode, costs (601.2b-h). A mode with no legal target can't be chosen (700.2a); with none left the card isn't offered and is refused
  before anything is logged (I15). "A higher most while you control a commander" is read once, as the modes are asked. (3) `CastChoices` (modes, each mode's targets, the
  promised opponent) rides the staged cast, `SpellCastEvent`, `StackItem.Choices` and `SpellCopiedEvent` (707.10); the flat `Targets` list still holds every mode's targets,
  so ward and "becomes the target" read one list. (4) On resolution each target is judged by its own mode; the spell does nothing only when it has targets and all of
  them are illegal (608.2b, INT-60), else the modes run in printed order, a pause inside one resuming with the rest (I18). (5) Gift: asked when an opponent can be
  promised; the draw is the first effect (702.174j); "if the gift was promised" is read from the stack item, also after that opponent left (INT-62). (6) Untargeted "prevent all
  combat damage to you and creatures you control" is one replacement entry whose recipients are matched as damage would be dealt, and "all creatures your opponents control
  able to block that creature do so" is expanded into pairs at each declare blockers step (611.2c, INT-61). (7) The equipped creature is read as the ability resolves, from
  last known information if the Equipment is gone (608.2h). (8) Player hexproof this turn is state (702.11c), read at the offer, the answer and the recheck. (9) A
  replacement ability refuses every field it doesn't know, and one a level too high by name; every damage replacement reads its `source` (609.7). (10) The greedy search of D78 is
  exact with one such attacker or with no minimum above one, so its note is logged only when attackers compete and one of them needs two blockers.
  Limits: a modal activated ability chooses exactly one mode; one modal spell or ability per card; refused by name: modal triggered abilities (603.3c), the same mode twice,
  a cost on a mode, pawprints, an opponent's choice, "that hasn't been chosen", gifts other than a card. Unknown fields in a replacement ability of a file older than v0.6 go through
  the lowering and aren't refused. Overload and flashback (rows 4 and 6 of the ruling) aren't built. Everything it adds to the DSL is v0.43; v0.42
  went to the compiler with 0.3.60 and is frozen (I13). No per-card code (I9).
- 2026-12-24 (0.3.66) — **D100.** *Casting a spell while something resolves; sources that left play; many hybrid symbols.*
  Walkthrough: mtg-reviewer `notes/cast-while-resolving-walkthrough.md`. (1) `castFree` asks `FreeCastRequest`: each way to cast one hand card, or none. `FreeCastOptions` makes the checks of `BeginCast` without the
  timing and at the free price; the offer and the answer both ask it. The limit is read once, when the effect is reached (608.2h). (2) `PendingCast.For` holds the staged run. Set, it means: no priority on a cancel,
  the question again from live state instead (734.1), the way to pay fixed to free, X fixed to 0. (3) The rest of the list travels in `CastPayTail.For` and `CastTail.Then`, not in an engine field: a sacrificed
  Treasure or a discard may wait on a 616.1 choice (I18). `Then` also runs when a replacement keeps the card off the stack; "if you do" then reads that nothing was cast. No `PriorityResetEvent` after the cast
  (608.2g, 117.3b); triggers wait as ever (603.3). (4) A caster who leaves while a discard waits on a choice: `RunCastPay` looks again whether the caster and the card are there. A normal cast had the same path and threw.
  (5) A preview leaves the cast out (`ReadsHiddenOrRandom`, I24). (6) `LastKnownInfo.Colors` keeps a battlefield object's derived colours when they differ from the printed ones; `SourceColorsNow` reads a gone
  source's from its last move in the log, for protection, "a red source" and Aura or ability targets (113.7a, 608.2h). Closes O-42. `DamageDealtEvent.GoneColors` keeps replay and logs readable without the scan.
  (7) `ManaCost.DistinctResolutions` lists identical symbols once per count (n + 1, not 2^n), in the order of `Resolutions`, so the default payment (D72) is unchanged; the options a player picks from are listed as before up
  to 6 symbols. Limits, refused by name: from another zone, more than one spell, a copy, an opponent casting, another price. The DSL additions are v0.44; v0.43 went to the compiler with 0.3.65 and is frozen (I13). Not built: Mosswort Bridge (hideaway). No per-card code (I9).
- 2026-12-24 (0.3.65) — **D99.** *Playing cards from exile; copied static and replacement abilities.*
  Walkthrough: mtg-reviewer `notes/play-from-exile-walkthrough.md`. (1) `PlayPermission` (0.3.10, 0.3.42) gains `Play` (land, spell or Adventure: 701.18b), `Until` and the turn it was given in. `PlayableOutsideHand` is the one answer behind
  the offers, `BeginCast` and `ValidatePlayLand`. (2) "This turn" and "until the end of your next turn" end at cleanup (514.2), "until your next end step" as that step begins, before triggers (500.4). The end is found when it comes (is it that
  player's turn, later than the turn it was given in), so extra turns and leaving players need no case. (3) `exileTop` reads its count once (608.2h) and moves the cards in one group; the objects they became are found from the log (400.7) and
  handed to the next effects of the list. (4) The later trigger is a delayed trigger with `YourStep`: the first such step of its controller's turn from its turn on. Its cards travel in an exile link with source -1, so leaving never returns
  them. It deals one hit, `times` for each card still that object in exile. (5) A chosen word is on the object (`ChosenWord`); `EffectiveTriggers` leaves out abilities of the other words, so a copy, a new controller and last known information
  need nothing more. (6) A count read by an effect may use `stats`; a static's count, which the layers read, may not (613.8).
  Step 0 (707.2): `EnteredDef`: static and replacement abilities of an entering permanent are read from what it is there, a copy included; a graveyard static still from the printed card.
  Limits: a token that copies a permanent isn't asked for its word (O-47), so it has neither ability; a source that left is read with its printed lifelink and deathtouch only (older than this slice); the refusals in COMPILER_README. Mystic Forge
  (row 4) isn't built. No per-card code (I9).
- 2026-12-24 (0.3.64) — **D98.** *Auras, and a payment that comes up short.*
  Walkthrough: mtg-reviewer `notes/aura-walkthrough.md`. (1) `enchant` holds a selector for any permanent; the loader gives it to the definition and the spell gets one target (303.4a). (2) `Auras.LegalHost` is the one test of
  what an Aura may enchant, read with the full characteristics (I21): the selector, "you" = the Aura's controller, protection from its colours. Hexproof and shroud are read only for the target (702.11b). (3) The host is on
  the move event itself (I4, I5): no trigger and no check ever sees an Aura on the battlefield without one. It is read from the spell's target at the move and again after a pause (I18). (4) 704.5m is a move in the usual
  batch, so it can be replaced and can pause. An Aura is never unattached. (5) An Aura put there without being cast (303.4f): the last step of the replacement pass asks an `EntryChoiceRequest` of kind `enchant`, after the
  616.1 order and every other entry choice; this retires D24. The options are read on the state before the event, so an Aura can't go on something entering with it (610.3d). (6) Nothing to enchant (303.4g): the pass
  answers "stays": no event, no application, the Seq given back; a spell goes to the graveyard instead. (7) Permanents returned in one event move in turn order of the players they enter under (101.4). (8) When a leave makes
  the engine ask the 616.1 order again, the choices made after the old order are asked again too; only the copy choice comes before it.
  Step 0 (601.2h, 734.1; review c495a70): a payment tail remembers whether a chosen source made less than it was chosen for, or a player left during it. Then the cast or activation is taken back, the attack is declared
  again, a payment on resolution counts as not paid. Anything else that can't be paid still throws. What was announced is undone by two events (`activationReversed`, `attackReversed`). Creature types are the CR's own list.
  Refused by name: enchant player, opponent or a card in a graveyard; an Aura that is also a creature (bestow); two enchant abilities; an Aura token; copying an Aura spell (608.3f); an Aura with an Adventure or as a face of a
  double-faced card; "enchanted [noncreature] is a [type]" (layer 4 reads the host). Not built: "this effect doesn't remove this Aura" (702.16n). No per-card code (I9).
- 2026-12-24 (0.3.63) — **D97.** *Convoke, improvise, and mana that triggers when spent.*
  Walkthrough: mtg-reviewer `notes/convoke-walkthrough.md`. (1) `TapRuleOf` turns the keyword into data: which permanents, and whether they pay for colours. (2) One question: `ManaSourcesRequest.Convoke`
  beside the sources. Each pick takes one symbol away; the first way in printed order that can be paid is what is left (I8). (3) In `PlanSource` a permanent is one unit with a mask of its colours, never {C}; one with a
  mana ability is one source with one more use, planned for its mana first. The offer, the greatest X and the cast ask the same `Feasible`. (4) The creatures ride on `CastPayTail` and are tapped after the
  sources (601.2g before 601.2h). `CastStillPayable` looks once more just before, for every cast. (5) Mana made while paying carries the same tags as mana made beforehand, through `SourceAdds`, which the projected pool uses
  too. (6) A pile whose rider has effects names its permanent (603.7e), so two Paths have two piles. The rider is queued like a reflexive trigger after `SpellCastEvent`, one for each mana: never doubled (603.2d).
  (7) `sharesTypeWith` is decided beside `Selectors.Matches`, which sees no game object (I21). (8) `tapped`/`untapped` in what a static affects is read from the live object: a status, no layer (110.5).
  Declared approximations: a cast that can't be finished after a player leaves, or after a mana ability changed a staged creature, is taken back with the mana kept in the pool; 734.1 would also let the player take back the mana
  abilities. A commander off the battlefield has its printed types (nothing changes them there yet). Creature types are a creature's subtypes without the artifact, enchantment and land types (205.3g-i).
  Refused by name: delve, giving convoke or improvise, "each creature that convoked it". No per-card code (I9).
- 2026-12-24 (0.3.62) — **D96.** *{X} in mana costs and activation costs.*
  Walkthrough: mtg-reviewer `rulings/engine/ENGINE-2026-12-24-x-costs-walkthrough.md`. (1) `ManaCost.X` counts the {X} symbols. The number is asked by `ChooseXRequest` after modes,
  way to pay and gift and before targets (107.3a, 601.2b), always, also when only 0 can be paid; cast without paying its mana cost, X is 0 and isn't asked (107.3b). (2) It is
  kept in `CastChoices.X` on the staged cast, the stack item, `SpellCastEvent` and `SpellCopiedEvent`, so a copy has the same X (707.10), and in `ManaAbilityActivatedEvent.X`.
  (3) `Costs.AtX` is the only place X becomes generic mana, in the base cost, so increases, commander tax and reductions follow as ever (601.2f, INT-14). A cost with an unset X can't be paid:
  `CanPay` throws, so a forgotten X can't pass for 0. (4) The greatest X offered is found by doubling and halving with `CastAffordable`/`Feasible`, the check every cast uses; no second rule. (5) Mana value counts X
  on the stack only (202.3e, `Costs.ManaValueOnStack`). (6) The amount kind `x` (with `times`, `plus`) and "up to X target ..." read the kept number; on a card whose own cost has
  no {X} they are refused by name (`v06.xAmounts`; 107.3i-k). (7) A copy asks for as many targets as the original has (`ChooseCopyTargetsRequest.Count`, 707.10c). (8) Reveal X plus
  one cards and choose: `LibraryLookRequest` with `Groups`, `Least`, `Destinations`; one card for each kind (INT-64), at least one when one can be (INT-63), moved in one group.
  Limits: refused by name: {X} on a permanent's own entry or trigger (107.3m), X in ward, equip and other costs, "X can't be 0", X in counters as a cost, mana to spend only on X.
  A copy's several targets are chosen all new or all kept; 707.10c lets the player change some and leave others, also illegal ones.
  An ability with {X} in its cost is never planned as a mana source for another payment. The greatest X counts the pool and the sources the engine plans, not mana made by hand in between.
  No trigger in the DSL reads a spell's mana value yet; the selector does. Rows 5 to 8 of the ruling aren't built. No per-card code (I9).
- 2026-12-24 (0.3.67) — **D101.** *Other ways to pay for a spell: overload, flashback, "pay {X} rather than its mana cost"; suggested payments and life.*
  Ruling: mtg-reviewer `rulings/engine/ENGINE-2026-12-24-left-over-cards.md`. (1) `WaysToCast` lists the costs a card may be cast for (118.9, 118.9a: one at a time): `free`, `printed`, `manaValue`, `overload`, `flashback`. The offer, `BeginCast`, the price
  and `AlternativeCostRequest` all read it, and each way is judged with its own targets, so an overloaded spell can be cast with nothing to target. Tax, increases and reductions apply to whichever cost was chosen (601.2f). (2) Overload (702.96a) is a text change: the loader
  parses the card a second time with mode `each` for `target`; `AsCast` picks the definition. The way is kept in `CastChoices.Way` on the stack item and in the cast and copy events, so a copy is overloaded too (707.10) and replay needs no guess. (3) Flashback (702.34a): cast from
  the graveyard at the card's own timing. "Exile it instead of putting it anywhere else" is applied where a spell leaves the stack: the move is proposed as the move to exile. Another replacement of the same move that would send the card elsewhere can't win under either 616.1
  order, since flashback's applies again to the new destination. The tapped permanent is a cost: chosen after targets, tapped with the payment, and not used for mana in the same cast; summoning sickness doesn't matter (302.6, no {T}). (4) "Pay {X}, where X is its mana value": the mana value as
  generic mana (202.3), for spells the static's filter matches; not listed where the mana cost is generic only, since it would be the same. (5) "For each creature exiled this way, its controller searches": the last controllers are read from the exile group (608.2h), one question a
  creature in turn order (101.4), the found cards enter in one group, then those players shuffle. (6) "Prevent all damage sources of the chosen color would deal this turn": a shield with the colour fixed at resolution, a source's colours read when it deals damage (609.7b).
  (7) `PlannedPreferringMana` finds the least life with which the mana sources still pay, for spells, attack taxes and activations; before, life stood in first (D77) and a program following the suggestion could pay its last life beside untapped lands.
  Limits, refused by name: overload or flashback beside modes, a gift or {X}; both on one card; costs with hybrid, Phyrexian or X symbols; another flashback cost than mana or tapping one permanent; a tap flashback on a spell with convoke or improvise; `exiledControllers` outside
  its two shapes. The rest of the plan's step 1 (Konda's Banner, Banner of Kinship) isn't built. No per-card code (I9).
- 2026-12-24 (0.3.68) — **D102.** *What an ordering question says; mana in any combination of colours; mana for some permanents' abilities; "remove X counters"; X is 0 when a spell is paid by mana value.*
  Ruling: mtg-reviewer `rulings/engine/ENGINE-2026-12-24-left-over-cards.md`, slice 2, and Sir's note of 2026-12-24 (A-4). (1) `TriggerOrderRequest.Items` and `ReplacementOrderRequest.Items` (EngineOrderItems.cs): name, text, cause, one for each id. A queued trigger remembers which
  ability it is and which objects set it off (`QueuedTrigger.Ability`, `Cause`), so the text is read from that ability and never guessed. `MayName` asks the player's own view whether the card may be named; if not, all three say "a hidden card". Built when the question is put, never in a
  preview. Ids, order and answers don't change. (2) "Add X mana in any combination of colors" (106.1, 605.3b): `ChooseManaMixRequest` asks once for the whole amount and takes only an answer that adds up. Listed effect lists `manaMix…` (alone, spent only on something, kept, both; triggered and
  activated). The amount is counted as the ability resolves (608.2h); 0 or less adds nothing and asks nothing. (3) Restricted mana (106.6) can also pay for abilities of a permanent that matches, on the battlefield only (Wizards 2014-11-24): `spendOnly.activate`; every check of an activation's cost
  counts the pool through `PoolForAbility`. A payment as something resolves is neither, so such mana never pays it. A pile made by a trigger carries its own restriction (`ManaPile.Only`), because the trigger may have been granted, so no ability index can name it. Kept and restricted go
  together. (4) `removeCounters` with `count` {kind: x} in an activated ability: X is asked as for {X} (107.3a), at most the counters there; once chosen it is an ordinary cost of that many. (5) An activated ability can put N named counters on its own permanent (`putNamedCounters`).
  (6) 107.3b: a spell with {X} in its mana cost, cast for its mana value (Kentaro) or by another way that isn't its mana cost, has X = 0 and isn't asked.
  Limits: such mana abilities aren't planned as sources, they are used by hand first; the mix takes two to five of the five colours, not colourless. Konda's Banner isn't built. No per-card code (I9).
- 2026-12-24 (0.3.69) — **D103.** *Paying {X} as an ability resolves; an Equipment for some creatures only; creatures that share with the equipped one; counters counted on entry; two better ordering texts.*
  Ruling: mtg-reviewer `rulings/engine/ENGINE-2026-12-24-left-over-cards.md`, slice 3, with the {X} walkthrough §5 and §7, `notes/aura-walkthrough.md` §7 and `notes/convoke-walkthrough.md` §9. (1) "You may pay {X}. If you do" (107.3f, 118.3; Depala): the usual yes or no, then
  `ChooseXRequest` with `SourceStackId`, 0 to the most that can be paid; after that it is a payment of X generic mana and the rest of the ability reads that X. 0 is paid: the "if you do" part runs with 0 cards. When only 0 can be paid, X isn't asked. A payer who leaves the game has
  paid nothing, for a fixed amount too. (2) `take: {all: …}`: every revealed card that matches one of the filters, moved together; no question. (3) `attachOnlyTo` (301.5b; Konda's Banner): equip still targets any creature you control (702.6a); as it resolves an illegal host leaves the
  Equipment where it is, and 704.5n takes it off a host that stops being legal. One place asks: `LegalEquipHost`. (4) `sharesWithHost` (613.4c): read in layer 7c from the host's colours and creature types after layers 4 and 5, as "has one of these". So the bonus is +1/+1 once however
  much is shared, the host shares with itself, and a host with no colour or no creature type gives nothing. `modifyPT` only: a grant would read layers in a circle. (5) `enterWithCounters` with a counter name and a count of your permanents (614.1c, 614.12, 122.6; Banner of Kinship): counted
  on the battlefield before the move, never itself. An entry that counts the chosen type is applied after the choice (607.2d) and is no candidate until then, so no order is asked between the two. (6) Ordering texts: a "when that mana is spent" trigger isn't ward; a destroy trigger names its target's kind.
  (7) Schema v0.44 was frozen by the compiler's pin of 0.3.67 while this was built, so v0.44 is back as 0.3.67 shipped it, and D102's and D103's additions are v0.45 (`Batch13Since`). Only engine 0.3.68 takes D102's under v0.44; nothing was compiled against it.
  Limits: a token isn't asked its choice (O-47), so it has no type and no such counters. Mystic Forge isn't built. No per-card code (I9).
- 2026-12-25 (0.3.70) — **D104.** *An ability makes a token that's a copy of a permanent; "at the beginning of combat"; the legend rule doesn't apply to some permanents.*
  Ruling: mtg-reviewer `rulings/engine/ENGINE-2026-12-24-token-copies.md` (its "Design" is the walkthrough). (1) `MakeTokenCopy` (`EngineCopyToken.cs`) is the one way to make a token copy (707.2, 707.5): the copy spell and myriad now call it, in the event order they had.
  (2) `copyPermanent` in a triggered ability copies the equipped creature, "it" (the object that set the ability off) or its own source, read as the ability resolves; one that has left is copied as it last existed (608.2h). For that, `LastKnownInfo.Copy` keeps what a copy
  was a copy of, only for copies, so no other log changes. Helm in play with nothing attached to it: no token (111.12). Helm gone: the creature it was last on. (3) "Except the token isn't legendary" is part of what is copied (707.9b): `ExceptSupertypes` on `CopyEntry`/`CopyIntent`,
  joined along a chain of copies and dropped in `TryEffectiveDef`, the one reader. `MoveZone` carries the whole `CopyIntent`, so an exception can't be lost there. (4) "That token gains haste" is a layer-6 effect on that token, with no end, never in the copy. "Sacrifice (exile) it at the beginning of the next
  end step" is a delayed trigger that names the token (603.7c); made during an end step it waits for the next turn's (`TurnOfNext`, shared with the zone returns). Only the controller of the delayed trigger can sacrifice it (701.21a, I23). (5) `beginningOfCombat` (507.1) fires beside upkeep's event, in every
  combat of the turn, before attackers. (6) 704.5j: the static `noLegendRule` leaves the permanents it matches out of every group. It is asked only where two of a name are found, so boards without one pay nothing. (7) Schema: additions to the open v0.45.
  Limits: a token isn't asked "as it enters" choices (O-47); a copy that would be an Aura isn't made (303.4f); the only exception built is "isn't legendary"; triggered abilities only, and no chosen target with these additions; which duplicate the legend rule keeps is still O-9. No per-card code (I9).
- 2026-12-25 (0.3.71) — **D105.** *Goad and requirements on attacks; "attacks and isn't blocked"; "assigns no combat damage this turn"; "when you do" after a token was made; a keyword for each equipped attacking creature.*
  Ruling: mtg-reviewer `rulings/engine/ENGINE-2026-12-24-small-shapes.md`, slice A (its "Design" is the walkthrough). (1) Goad (701.15) is a mark on the permanent, `GameObject.GoadedBy`, one bit for each player who goaded it: not an ability, never copied, kept through a change of
  controller, gone with the object. A mark ends as the next turn of the player who goaded begins, or would have begun if they have left (800.4m); an extra turn passes nobody (`Goad.EndingMarks`). (2) 508.1d: `MustAttack` (`EngineGoad.cs`) gives, for one creature, the players it may
  be sent at so that it obeys as many of its requirements as it can; the request (`AttackerOption.MustAttack`) and the check of the declaration both read it. Only players it can attack for free set how many that is, because nobody has to pay; one that costs may still be chosen when it
  obeys as many. Creatures don't limit one another today, so each is judged alone: "no more than one creature can attack" would join there. (3) `attacksUnblocked` (509.3g) is found in `DetectBlockTriggers`, from the committed declaration of each defender (802.4a), also from the empty one of a
  defender who has nothing to block with. No card in the game reads it: nothing is looked at. (4) `assignNoCombatDamage` (510.1a) marks the object with the turn; `DealsThisStep` reads it, so both damage steps, later combats of the turn and the preview do. It is no prevention: there is no event. (5) `reflexive` with
  `when: {created: true}` right after the making of one Equipment token (603.12): the ability triggers citing the token's creation and carries that token's id. (6) The group "attacking creatures with an Equipment on them" is locked as the ability resolves (611.2c). (7) `historic` as a cast trigger's source, and
  `limit: oncePerTurn` on it (`v06.triggerLimit.also`). (8) Schema v0.46 (`Batch14Since`): the compiler took v0.45 while this was built, so v0.45 is frozen as 0.3.70 shipped it (`REVIEWER_STATUS.md`).
  Limits: goad only as "goad target creature", alone in an activated ability; "attack a planeswalker" comes with planeswalkers (701.15b); "when you do" after a token only for one Equipment and only to attach it; no Saga loads, so none counts as historic yet. No per-card code (I9).
- 2026-12-25 (0.3.72) — **D106.** *Changeling; riot; "creature spells you control can't be countered"; an ability and a creature type gained with no end.*
  Ruling: mtg-reviewer `rulings/engine/ENGINE-2026-12-24-small-shapes.md`, slice B (its "Design" is the walkthrough). (1) Changeling (702.73a) works in every zone (604.3), so it isn't a layer effect: the loader adds the one subtype `every creature type` to the definition, and `Changeling`
  answers every question about creature types from it: a filter, "of the chosen type", "shares a creature type", and the loss of one type (all the others stay). A noncreature permanent keeps the mark (a creature type is still a type of the card). It is no land, artifact or enchantment type. (2) Riot (702.136a) is a
  replacement of the entry (614.12), asked like a chosen color; two instances ask twice (702.136b). The counter joins the entry; "haste" is a layer-6 effect with no end on the object that entered, made right after the move, so a control change keeps it and leaving loses it. The printed keyword becomes the same
  replacement. (3) `cantBeCountered` (101.2) is a rule static: a counterspell may target the spell and resolves, its other effects happen, and only the countering doesn't. It is asked as the counterspell resolves, for effects that counter and for ward's; a spell with no legal target still doesn't resolve
  (608.2b), since nothing counters it. (4) "Gains bushido 1 and becomes a Samurai" (611.2c, 205.1b): two effects on the target with no end, in layers 6 and 4; each use adds another bushido, and each triggers (702.46b). They retire once every object they name has left. (5) A counter with a name on a target creature goes
  through the one place that puts counters. (6) `$keyword` in a listed shape refuses the keywords only a card's own text can have (`ownKeywords`). (7) Schema: additions to the open v0.46.
  Limits: a token isn't asked as it enters (O-47), so riot for others must say `token: false`, as Rhythm does; "can't have counters put on it" doesn't exist in the engine, so the ruling about it (2019-01-25) has no test; changeling and riot can't be granted by another card or given to a made token; Sensei's effects only as that one list. No per-card code (I9).
- 2026-12-25 (0.3.73) — **D107.** *Planeswalkers, the rule.*
  Ruling: mtg-reviewer `rulings/engine/ENGINE-2026-12-24-planeswalkers.md`, slice 1 (its "Design" is the walkthrough). (1) `types` may hold `Planeswalker` with a whole `loyalty` of at least 1 (306.5a). "Enters with that many loyalty counters" (306.5b) is lowered to an entry replacement of the card itself, so a cast, a return, a
  token copy and a copy all find it, with the printed number (707.2). Loyalty is the counter kind `loyalty`; the type is in no list that makes tokens or changes types. (2) A loyalty ability (606) is an activated ability whose one cost is `loyalty` with a signed amount. Timing and "once a turn" follow from the cost (606.3), so the card
  can't say them. The use is kept beside the "once each turn" uses, once for the permanent, whoever controls it. The cost is one counter event (none for 0). Such an ability is never a mana ability (605.1a). (3) The result of damage is stated on the damage event, after every replacement and redirection: `LoyaltyLost`, never more than there
  is, and `Unmarked` when it isn't a creature (120.3c, 120.3e). `Amount` stays the damage dealt, for lifelink and triggers. So the applier needs no layers (I4), and both fields are absent from other logs. 704.5i looks at the counters first. (Corrected 0.3.74: other permanents did cost something, about 2% of a game; see D108 (1).) (4) `AttackerDecl.PlaneswalkerId` beside the defending player, who
  is its controller (508.5): everything that reads the defending player is right without a change. `AttackedNow` is the one answer for damage: a player, the planeswalker, or nothing once it has left combat (506.4c, 510.1b). (5) 506.4 is looked for with the state-based actions, only during a combat: a new controller, or no longer a
  creature or a planeswalker, removes the permanent. (6) `attackCost` covers attacks on planeswalkers only with `defender: youOrPlaneswalkers`. (7) Goad: a planeswalker obeys "attacks if able" and never "a player other than" (701.15b; Wizards 2023-06-16). (8) "Damage to you" leaves planeswalkers out (306.7). (9) `PermanentView.Text`
  for a token copy whose exceptions change its text (review of PR 47, R2). (10) Schema: additions to the open v0.46.
  Limits: no "−X", no counted loyalty, no planeswalker token, no emblem, no planeswalker as a face of a double-faced card, no granted loyalty ability, no cost changer for one (606.5), no "activate a second time", no battle. Each is refused by name where a card could say it. No per-card code (I9).
- 2026-12-25 (0.3.74) — **D108.** *The first planeswalker cards.*
  Ruling: mtg-reviewer `rulings/engine/ENGINE-2026-12-24-planeswalkers.md`, slice 2 (its "Design" is the walkthrough). (1) Speed: `CardDatabase.AnyPlaneswalker` says whether any card of the database given to the game is a planeswalker. Without one, the walk for 704.5i, `Planeswalkers.Is` and the list of attackable planeswalkers end at once; and
  "is this a creature" no longer builds a list of types. (2) Six effect lists are shapes judged whole (`AbilityShapes`), five abilities and one spell. `SharesTarget`: all effects of the ability are about its one target. "Up to one target" (115.6): `AbilityTargetsRequest.Min` 0; with none chosen only what isn't about the target
  happens; with one that has become illegal, nothing (608.2b). "Tapped" is part of the target's quality, checked as it is chosen and again on resolution. (3) "That player's next end step" is the owner's (Wizards 2023-02-04): `DelayedTrigger.StepOf`. It goes when that player leaves, since the step never comes. A returned card's own
  "at the beginning of the end step" misses that step (603.7). (4) "For each player, choose a creature" and "each player may choose" keep the answers in the staged `PendingEffectChoice` and work out the next question afresh after each answer and each leave (I18, 800.4a); then everything is sacrificed, or destroyed, as one event. A player's
  only creature is kept unasked. Choices aren't targets. (5) "No more than N creatures can attack" is a restriction on the declaration (508.1c): counted in `WhyTooMany`, for each combat and each planeswalker; not for creatures put onto the battlefield attacking (508.4c). (6) With 508.1d: when only planeswalkers with a limit
  can be attacked for free, goaded creatures share those places; `MustAttackTogether` says how many of them must attack, and none must by itself. (7) "As long as it entered this turn": the condition `enteredThisTurn` reads the turn of entry, so a new object is new (400.7), whoever controls it. (8) Both statics are `wholeStatics`:
  one form each, everything else refused by name. (9) Schema: additions to the open v0.46.
  Limits: the attack limit only on the planeswalker itself, not on players ("can't attack you") or by other permanents; "up to one" only in these shapes; myriad still sends its token at the player only (702.116a, the ruling's row 5). No per-card code (I9).
- 2026-12-25 (0.3.75) — **D109.** *Class levels, ignored dice, a permanent put beneath the top X cards.*
  Ruling: mtg-reviewer `rulings/engine/ENGINE-2026-12-25-classes-dice-sagas.md` (it is the walkthrough), rows 0 to 3; row 4, Sagas, is not built. (1) A Class (717): the card file keeps the printed bars as abilities of the kind `classLevel`. `ClassLevels.Of` judges and lowers them in one place: the bar becomes an activated ability "only at level N-1, as a sorcery" whose effect is
  "this becomes level N", and each ability under a bar carries the least level it exists from. The level is `GameObject.ClassLevel`, written by `ClassLevelChangedEvent` only, null for level 1, and not copied (707.2, 717.2b); a new object is level 1 (400.7). The level gates by a static's condition and by `TriggerDef.AtLevel`, so an ability under a later bar is not there, rather than there and useless.
  Two level abilities on the stack: the second one finds the level already gained and does nothing. (2) "Roll that many dice plus one and ignore the lowest" (706.6): `extraDice` is a whole static; several of them add up. `RollDiceNow` is the one place that rolls: the lowest results leave `Results` and are kept in `DiceRolledEvent.Ignored` for the record, so no reader of results, sums,
  "that much" or triggers can count them. (3) "Put into its owner's library just beneath the top X cards": the depth is part of the one move (`ObjectMovedZoneEvent.LibraryBeneath`), so there is no moment at which the card is on top; with fewer cards it goes to the bottom. A commander's owner may still put it into the command zone (903.9b), and a replacement that sends the
  card elsewhere drops the depth. (4) "Exile this" is a cost of its own (`exile` with `self`), paid with the others and given back when the activation is taken back. (5) `V06.WholeStatics`, `AbilityShapes`: one form each, everything else refused by name. (6) The kept creatures of "for each player, choose a creature" remember for whom each was kept (`ChosenFor`): when a
  player leaves, a kept creature that goes back to its owner no longer counts for that owner's own choice. (7) Schema: additions to the open v0.46.
  Limits (O-79): level bars with other costs than mana, activated abilities under a bar, "when this Class becomes level N", rerolls and dice modifiers (706.3), "exile this" in a mana ability. No per-card code (I9).
- 2026-12-25 (0.3.76) — **D110.** *The top card of the library, and a card exiled face down.*
  Ruling: mtg-reviewer `rulings/engine/ENGINE-2026-12-25-hidden-cards.md` (it is the walkthrough), all rows. (1) "You may look at the top card of your library any time" (401.5): `TopSeenBy` is the one answer to who sees it, and the view, the offers, the check of a cast and a refusal's text all ask it. While a cost is being paid the card that comes to the
  top is not seen; the engine knows this by `_paying`, set as a payment starts and cleared when it ends or is taken back. It is no part of the state: between two decisions of a payment it is rebuilt by the same path that asks. (2) "You may cast artifact spells and colorless spells from the top" is a static of its own (`castFromTop`); `CastableFromTop` judges the spell as it
  would be cast (601.3), so each half of an Adventure card by itself. `colorless` is a selector word for spells only. The checker refuses `castFromTop` without `seeTopCard`, and "play the exiled card" without hideaway (`cardNeeds`). (3) Hideaway (702.75a): the look, the face-down exile and the rest at the bottom in a random order is one shape. The card is linked to the
  permanent (607.2a); `ExileLink.FaceDown` hides it, `Lookers` says who has seen it. Whoever controls the permanent may look from then on, and keeps that when control moves or the permanent leaves (406.3). A face-down exiled card has no definition id for any other seat, in a view, an offer, an ordering text or a refusal. (4) "You may play the exiled card without paying its
  mana cost if ... total power 10 or greater": the power is counted once, as the ability resolves (608.2h). A nonland card goes the way of a cast while resolving (D100); a land is played, only on your own turn and with a land play left (305.2b, 305.3). Several cards linked to one permanent are asked one after another (607.3). (5) The log holds
  the identity, as it does for a draw; the log is the runner's. (6) Schema: additions to the open v0.46.
  Limits (O-80): playing lands from the top, "play with the top card revealed", other conditions of hideaway cards, face-down spells and permanents. No per-card code (I9).
- 2026-12-25 (0.3.77) — **D111.** *What a player who left still controlled.*
  Ruling: mtg-reviewer `rulings/engine/ENGINE-2026-12-25-monarch-sneak.md` (it is the walkthrough), row 0. (1) 800.4a: the fold of `PlayerLeftEvent` takes the leaver's own cards and what isn't a card on the stack; another player's card on the stack stays an object until its exile is logged. `ExileLeftBehind` then exiles those cards and every permanent whose derived controller (I23) has left, by
  ordinary moves (I5), at once, before anything is asked again; the same when a player loses. (2) 800.4c: the main loop asks again at each pass, only once somebody has lost, so a permanent a third player holds through an effect goes when that effect ends. (3) While a simultaneous event is open, or a stored replacement of a zone change could ask something during another staged choice, the permanents wait for that
  pass. (4) In a preview a commander that is face down is hidden like any other card (406.3).
- 2026-12-25 (0.3.77) — **D112.** *The monarch.*
  Row 1. `GameState.Monarch` is null and unwritten until somebody is the monarch, so older logs keep their bytes; `MonarchEvent` alone sets it. The two triggers of 726.2 are queued by the engine with the rules-made definition `rules::monarch` and source object -1, so every reader of a definition works and the view shows no source. Who was the monarch as it triggered draws; "its controller" is read
  as the second resolves, by last known information if it is gone (608.2h). 726.4 is a step of a player's leaving. `noMonarch` is an intervening if (603.4), `becomeMonarch` an effect (you), `ifMonarch` a gate on the equip ability's own reduction, fixed as the cost is determined (601.2f).
  Schema v0.47 (`Batch15Since`), for D112 to D114: the compiler took 0.3.76 while this was built, so v0.46 is frozen as 0.3.76 shipped it.
  Limits: the initiative (727), "becomes the monarch" for another player, the gate on other abilities.
- 2026-12-25 (0.3.77) — **D113.** *Finality counters, and creatures cast from your graveyard by a static.*
  Rows 2 and 3. (1) 122.1h: `ReplacementEngine.RulesEntries` makes up one replacement (id index 60) for a move from the battlefield to a graveyard of a permanent with the counter, beside protection's (index 61). It is never stored, is one however many counters there are, is ordered with the others (616.1) and isn't an ability. (2) `castFromGraveyard` is a static beside `castFromTop`: its form holds "during your
  turn" and the counter. `GraveyardStaticAllows` reads it afresh; nothing is granted. As the cast begins it is settled whether only the static allows it; then `CastChoices.EntersWith` carries the counter to the entering object (614.12), read again if the move pauses (I18). With another permission there is no counter. A copy isn't cast and gets none. (3) `stats` over spells reads the card's own power and toughness, only in a member of `anyOf`.
  `finality` as a counter name stays refused everywhere else. Schema: additions to the open v0.47.
- 2026-12-25 (0.3.77) — **D114.** *Sneak.*
  Row 4. `Ways.Sneak` stands beside the other ways (D101), but `CanCastNow` is asked for the others and `SneakNow` for this one: your own declare blockers step, with an unblocked attacker you control. The creature is chosen as the flashback's tapped permanent is (`AbilityCostChoiceRequest`, kind `return`), returned once as costs are paid, and what it attacked is noted in `CastChoices.Sneak` before it leaves. The
  creature enters tapped, then `AttackerAddedEvent` (which can now name a planeswalker) adds it to the combat, never declared (508.4); if that player or planeswalker is gone it isn't attacking (508.4a). The first-strike step is worked out from the creatures in combat, so a double striker that came in makes one (510.4). A returned creature may still make mana for the cast (601.2g). Schema: an addition to the open v0.47.
  Limits (O-81, D111 to D114): the initiative (727); finality counters placed by other effects; sneak on noncreature cards; myriad at a planeswalker (702.116a, row 5 of the ruling, left out; `AttackerAddedEvent` can name one now). No per-card code (I9).
- 2026-12-26 (0.3.78) — **D115.** *Big boards at a normal pace (O-69).*
  Ruling ENGINE-2026-12-25-slow-boards. No rule, event or DSL word changes, and every log keeps its bytes. (1) `ReadMemo` (`LayerReadMemo.cs`), one per `GameState` in a `ConditionalWeakTable`, made when a state is first asked: per object its layer 5, 6 and 7 entries, keywords and power/toughness; per source, "you" and condition the answer of `StaticConditionHolds` for `controls` and `host`, outside the layer-2/4 pass. It answers only for the state's own object (by reference), and not at all while the state has no continuous effects. What it hands out is read-only: `EffectiveKeywords` returns `IReadOnlySet`, the entry lists are arrays only read inside the module. (2) `ContinuousEffectEntry.Layer` is settled whenever `Node` is, `with` included, so the record's comparison by value holds; it is not in the JSON, and explicit orders keep the redeclared `Node` in its old place there. (3) `KnownDefinitions` collects ids from the state instead of a built view, and is kept while state, request, seat and `_paying` are the same; a test holds it against the view. (4) `WardCosts` walks the keywords only when something gives ward.
  Test switches aren't in the state: one that a layer read depends on is set through `EffectHooks.AnewAfter`, which drops every memo. Rejected: a memo on the object or in the state (I2, I10); filling it ahead (most states are read little).
  Limit: the first calculation for each state is as slow as before.
- 2026-12-26 (0.3.79) — **D116.** *Copies on the stack and new targets (closes O-44; ruling ENGINE-2026-12-26-stack-copies).*
  (1) **A copied ability is one event, `AbilityCopiedEvent`,** with the whole new stack item (707.10): same source, same effects, what was seen as it triggered, X and modes; its controller is
  whoever made the copy. It is not a trigger placed on the stack and not an activation, so nothing that counts or adds triggers sees it (603.2d). The original may have lost its source (113.7a).
  (2) **New targets are one event, `TargetsChangedEvent`,** with all targets afterwards, written only if at least one is new. The questions come first, one for each word "target", and nothing is
  logged before the last answer. The number of targets never changes, a target that stays may be illegal by now, a new one must be legal, and only the final set counts (115.7d, 115.7f).
  (3) **Judged for whom:** an original's new targets for the original's controller, a copy's for the copy's (115.7e). Whoever changes them only chooses.
  (4) **"Becomes the target" sees only what is new** (603.2e): a permanent that was a target and stays one is not a target anew, so ward doesn't trigger again for it. For a copy every target
  is new: the copy never had one before.
  (5) **The copy of an Aura spell, and of any permanent spell, becomes a token as it resolves** (608.3f). It takes the way of a resolving Aura and is not "created": no `TokenCreatedEvent`, so I19
  stands as it is. Changes the older copies of permanent spells: their permanent is now marked as a token.
  (6) **What is added to a roll** is in `DiceRolledEvent.Added`; the logged die stays what it showed. The lowest die is ignored before the number is added; it is not raised to 0 when negative
  (107.1b). A row of the table may lie above the die.
  Not built: "change the target" (115.7a to 115.7c, O-82), "copy target creature spell" (O-83).
- 2026-12-26 (0.3.80) — **D117.** *Attacks each combat if able, and whom a creature can't attack (ruling ENGINE-2026-12-26-chaos-dragon-wording).*
  (1) **"Attacks each combat if able" is a requirement beside goad** (508.1d), counted for each creature from its present abilities: losing them ends it, a copy has it. It is obeyed by any attack; nobody has
  to pay for one (508.1d), and paying for one creature doesn't let another stay home.
  (2) **Whom it can't attack is a mark on the creature** (`AttackBar`, set by `AttackBarredEvent`), with the turn and the combat it is about. It is not cleared: in another combat it says nothing. It is on
  the object, so a Dragon that left and came back has none (400.7).
  (3) **Restrictions come first** (508.1c): barred players and the planeswalkers they control as attackers are declared are not offered, and the requirements are counted over what is left.
  (4) **The roll:** every player still in the game, from the active player on (101.4), each roll the roller's own. The highest is taken over all of them; every opponent who has it is barred, also when
  its controller ties with them.
  (5) **Places at a planeswalker that only so many can attack** (D108) are now shared among creatures with any requirement, those with the most first; before, only goaded ones were counted.
  Limits: `attacksIfAble` for the source only and without a condition; no "attacks that player if able" and no "can't attack" outside this shape.
- 2026-12-26 (0.3.81) — **D118.** *Sagas, and Summon: Yojimbo (ruling ENGINE-2026-12-25-classes-dice-sagas, row 4).*
  (1) **A chapter is a triggered ability with a number.** The card file names chapters by number and never a lore counter: the entry with one (715.3a), the turn's counter (505.4) and the sacrifice (704.5s) are rules, given to
  every card with chapters. `lore` stays refused in ordinary counter words.
  (2) **Chapters are found where counters are put**, whoever puts them: every chapter above the old number, up to the new one (715.2b), queued together. Removing counters finds nothing.
  (3) **The turn's counter** goes on before anyone gets priority and doesn't use the stack, so chapters and "at the beginning of your first main phase" are put on the stack together, ordered by their controller (603.3b).
  (4) **The number is on the queued trigger and on the stack object.** A Saga at its last chapter stays while one of its own chapters, any of them, is in either place. A copy of a chapter ability wasn't triggered (707.10): its
  number is 0 and it keeps nothing.
  (5) **Chapters are read from the abilities it has now.** Without any it gets no counter and isn't sacrificed.
  (6) **The attack tax is a fact about the player** (`PlayerState.AttackTaxes`), not a mark on creatures or a static of the Saga: it covers creatures that come later (611.2c), outlives its source, and is on the player only,
  not on their planeswalkers. It ends as that player's next turn begins, or would have begun (800.4m). It adds to other costs (508.1h).
  Limits: read ahead, removing a lore counter, Sagas with another face (O-85); this tax with "until your next turn" only.

- 2026-12-26 (0.3.82) — **D119.** *Cards with a prepare spell, and Lorehold Archivist (ruling ENGINE-2026-12-26-prepared).*
  (1) **The prepare spell is a definition of its own** (`[card]::prepare`), named by the card; the card and the permanent have only the creature's characteristics in every zone (723.2). A copy of the permanent has the prepare spell too, never the mark (723.3a).
  (2) **The mark is the copy's id.** `PreparedEvent` sets `GameObject.Prepared` and makes the copy in exile in one step; every fold that takes the permanent off the battlefield takes the copy with it. No state-based check looks for leftovers.
  (3) **Who may cast it is asked at the cast**: the permanent's derived controller now (I23), so the right follows the creature. Casting it is the ordinary cast from exile, with its costs, targets and triggers.
  (4) **Unprepared is an event of its own, right after `SpellCastEvent`** (601.2i). A cast taken back before it leaves the creature prepared and the copy in exile. A copy of the spell on the stack unprepares nothing.
  (5) **`graveyardCount` counts cards**: the caster's own graveyard, no tokens; asked when the trigger would trigger and again as it resolves (603.4).
  (6) **"A copy of it" after "exile"** copies the printed card (707.2), not what it last was on the battlefield; the token is made before the owner of an exiled commander may move it on (903.9a).
  (7) **Found on the way (707.8a):** a token that is a copy of a double-faced card kept its front face after it transformed (since D104). The fold of `TransformedEvent` now turns the copied definition over with it.
  Limits (O-86): {X} in the prepare spell's cost, "becomes unprepared", "enters prepared", other ways to become prepared than a trigger's own "this creature", choosing a card name (723.5). A cast's mana sources are used before its card moves to the stack, so a prepared creature sacrificed for the mana for its own spell takes the copy with it and the cast is taken back; no printed card can do that.
- 2026-12-31 (0.3.86) — **D120.** *Numbers never flip (ruling ENGINE-2026-12-31-numbers-never-flip).*
  (1) **A departure from the CR.** The rules set no maximum; the engine holds life, damage, counters, power and toughness, mana and computed amounts at 1,000,000,000, and at −1,000,000,000 below (107.1b lets life totals and power be negative). Before, a sum past 2,147,483,647 turned negative and its player lost (704.5a).
  (2) **One module.** `Numbers` adds, subtracts and multiplies in 64 bits and holds each result before the next step, so no chain can overflow either. Values stay 32-bit: events, logs and `PlayerApi` types are unchanged.
  (3) **Held at each step, so near the end the order shows:** 1,000,000,000 + 5 − 5 is 999,999,995. A gain that changes nothing at the end is no life gain event (119.10), so nothing triggers on it; a +1 loyalty cost can still be paid there.
  (4) **Comparing is exact.** What a pool holds against what a cost asks is compared in 64 bits (`Exact`): held totals would look equal.
  (5) A refused payment's message writes more than 100 mana of a colour as a number, not a symbol each (it ran out of memory, I15).
  Limits: ids, positions and turn or cast counts are not game numbers. Anything done once per unit (creating tokens, drawing, rolling dice) still takes that many steps: 10,000 tokens take about 14 s to create and as long again per pass of priority.
- 2026-12-31 (0.3.87) — **D121.** *What a player reads: trigger lines, why there is no target, public choices (ruling ENGINE-2026-12-31-player-facing-facts).*
  (1) **Read, not stored.** A trigger's line, the reasons and the choices are worked out from the log (I7, I8) and the state when a view asks. Events, state and answers stay as they were, with three facts added for the reader and read by no
  rule: the card a roll was for (`DiceRolledEvent`), the card that asks for a word (`ChooseWordRequest`), and the word an effect was made with (`ContinuousEffectEntry.Chosen`, `ChosenBy`). The last is state, so a replay carries it.
  (2) **One wording.** The stack line, a trigger's target prompt, its "you may" and its dropped reason use the ordering question's item (D102): the cause, then the card's sentence. `TriggerName` stays in the log only.
  (3) **Why there is no target** asks the ordinary target list again as if shroud, hexproof and protection weren't there (`_asIfUnprotected`); what it finds is what they stopped. No offer or legality check runs with that set. The list is
  worked out once per request, for the seat that is asked.
  (4) **Public choices are a list of kinds.** An answer of any other kind is told to nobody, so a new request is hidden until someone adds it here. Choices of a cast are told from the event that puts it on the stack, never from an answer that
  can still be cancelled (I15).
  (5) **Found on the way:** the ordering question's text for a "when you do" trigger whose target is "power less than [the source]'s" (Auron) threw; it now reads the bound spec, as targeting does.
  Limits: an effect remembers a colour or a creature type, not a die result or X (its size shows them); a colour of mana picked inside a payment isn't told; a trigger dropped for want of a target says why in the log only.
- 2026-12-31 (0.3.88) — **D122.** *Identical tokens as one group (ruling ENGINE-2026-12-31-identical-tokens, walkthrough `docs/walkthroughs/2026-12-31-identical-tokens.md`).*
  (1) **Beside the state, not in it.** One object with a count was rejected: it would change the state, the events and the log, and every place that targets or chooses one token. Each token stays an object; `TokenGroups` keeps, for a
  state with at least 24 tokens (or 200 permanents), which of them are the same, and the engine works an answer out once per group (I25).
  (2) **What makes two tokens the same** is the whole record but its id, what it copies, its place in combat, the resolved effects that hold it, and its own constant effects on itself with their place among the timestamps. Anything
  that names a permanent makes it alone.
  (3) **Carried by event.** The index of the next state is made from the last one for the events that touch one or two permanents; every other event leaves none, and it is built anew when asked for. This is not what D115 ruled out: D115 is
  about answers, and the index holds none.
  (4) **Rare things have lists:** attachments by host, hone counters, what changes costs, what watches for an event, attackers and blockers by id. The walk over the whole board for each answer was most of the time.
  (5) **A preview may log 20,000 events plus 4 for each permanent,** so that 10,000 attackers don't run into it. Its limit of 2,000 decisions stays.
  Limits: tokens that each pump the others are each alone, and so are creatures that block or are blocked; a stack of 1,000 triggers is still told line by line in every view.
- 2026-12-31 (0.3.88) — **D123.** *Paying to attack with one creature doesn't let another stay home (508.1d; R-13, decided by the user on 2026-12-31).* Two creatures must attack, every player costs mana to attack, and only a planeswalker that one
  creature may attack is free. A creature declared at a place it pays for takes none of the free places, so the others are judged on those alone: the second must attack the planeswalker. If the first attacks the planeswalker, the second may stay
  home, because it would have to pay. The rules don't settle it; the Wizards ruling on Summon: Yojimbo (2025-06-06) points this way. Closes the open part of O-84.
- 2026-12-31 (0.3.89) — **D124.** *What the screen can tell about mana and about spells that hit everything (ruling ENGINE-2026-12-31-screen-facts).* `PlayerApi` 1.38.0, `PLAYER_API.md` §4zg.
  (1) **Public facts only.** The numbers come from the board, life totals and the number of cards in a hand, never from what the cards are, so that a number can't give a hand away. All seats share one answer for a state.
  (2) **The most a player could still make, and never too much.** The total is made of steps that can really be taken, one after the other: sources that cost no mana, then those that pay mana and give back more. Where a better order, a
  choice, a die or an endless ability might give more, the number is marked "at least". Tests play out every order on small boards and compare.
  (3) **Each colour by itself.** A dual land counts under both of its colours. Splitting it would need the player's choice.
  (4) **The last life isn't spent.** An ability that would leave the player at 0 is not usable and not counted: they lose before they can use the mana (704.5a). Mana with a limit on its use does count.
  (5) **"Hits all" is read from the card's effects as chosen,** for creatures and for permanents apart. All nonland permanents counts as all creatures; a group that leaves some creatures out by a quality isn't all; a table
  result counts before the roll. It doesn't look at indestructible or toughness.
  Limits: a triggered mana ability (605.1b) isn't counted; the engine has no card with one yet. A choice of what to sacrifice for mana only marks the number "at least".
- 2026-12-31 (0.3.89) — **D125.** *A question of order that leads to another question of order (616.1f; ruling ENGINE-2026-12-31-instead-chains). Closes O-87.* With three or more effects that each replace the same event, the second question came while the
  answer to the first was still being carried out, and three things got lost.
  (1) **What comes after goes along.** The rest of a spell (its own last part, or a loop's next steps) is now the tail of the event that replaces the first one (`RemainderTail`), as it already was when nothing was asked. Before, it was dropped at the second question: the spell never left the stack and resolved again and again.
  (2) **A paused run of draws remembers which effects already applied to it** (614.5; `DrawListRemainder.ExcludedIds`). Before, the later draws started afresh and each was doubled again, until the library was empty.
  (3) **What is staged already runs first.** `SetRemainder` puts the outer loop's rest behind the inner one's (`BothRemainders`, `TailRemainder`) and never in its place. Every caller was read: each starts its step with no tail of its own, so none meant to replace.
  Limit: O-88.
- 2026-12-31 (0.3.90) — **D126.** *Do it again, N times (733.2; ruling ENGINE-2026-12-31-repeat-a-loop, walkthrough `docs/walkthroughs/2026-12-31-repeat-a-loop.md`).*
  (1) **A round is read back from the log:** from a player's earlier priority to now, at the same place (step, priority, the same things on the stack). The engine keeps a mark (log position and state) at each use of priority, for the step; the states in between are folded from the events (I4).
  (2) **It is played, not computed.** The same choices go through `SubmitOne`, so triggers, state-based actions and replacements happen as always. `DriveLoop` is a loop, never recursion; passes are made in `AutoAdvance` without building a request's offers, and an ability is asked for alone (`AskOnlyAgain`).
  (3) **An answer names objects by what they are to the round** (`LoopNames`): made in it, the same, what it became (400.7), one just like it. Like tokens may be one option (I25). Nothing the engine suggests is taken instead: it could use what the player is keeping.
  (4) **The first difference ends it,** with the ordinary request of that moment.
  (5) Different from the walkthrough: passes are logged as decisions too, after what they led to, so a loop's log reads like one by hand and a loop can follow a loop; answers the loop gave are marked `ByLoop` and keep only the options chosen (1,000 offers a round would not fit in memory at 10,000 rounds);
  `MustAct` counts only actions that can be paid for, and a cast taken back doesn't end it; a pass is marked only for a player who has done something in the step.
  Limits: one step only, so no extra combats; loops of only mandatory actions aren't called a draw (733.4, 104.4b); no loop that two players share (733.3); like tokens made by two different cards aren't "just like" each other; a round that leaves mana over differs when the pool alone pays for the next one.
- 2027-01-01 (0.3.91, v0.50) — **D127.** *One effect on any permanent a card can describe (115.1, 601.2c, 602.2b, 603.3d, 608.2b; ruling ENGINE-2027-01-01-one-effect-any-permanent).*
  (1) **One table** (`DescribedTargets.Table`): eight effects, each with the kinds of ability where it takes a target and where it takes its own permanent, and the slots it may say. The loader judges by it, the manifest prints it (`v06.describedTargets`, I12), and the manifest's own reader (`ManifestOracle`) reads only that.
  (2) **A description is any words of the selector** known for a target, in any number, not a list of accepted combinations. What a target is chosen by is what it is read by again as the ability resolves: one selector, the full characteristics view (I21).
  (3) **An older shape keeps what it already takes.** The table is asked last: an effect goes through it only when the rules as of the same version, without the table, refuse it. So files up to v0.49 load into the same definitions and their logs are the same bytes (I13). The older shapes weren't removed, as the ruling had hoped: their files still load through them.
  (4) A spell's `targets` word may say less than its description, never more. (5) "Until this leaves the battlefield" is the exile and the link of Banishing Light (610.3); a declined "you may" makes no link.
  (6) `check-card` plays every such effect on a board built from its description: one permanent that fits, and for each word one that fails by that word alone.
  Limits (O-90): one target, one effect, no "up to one"; no amount from the trigger's event; no delayed trigger; not in a modal spell's modes; a trigger doesn't move its own permanent (400.7e); the supertype Snow isn't in the DSL.
- 2027-01-01 (0.3.92, no schema change) — **D128.** *A player program plays ahead on a game of its own, on guessed cards (401.2, 402.3, 406.3, 903.3; ruling ENGINE-2027-01-01-play-ahead, its walkthrough).*
  (1) **Full rules, not a sandbox.** A preview leaves hidden things out; here they are guessed, so every rule runs and every question can come up. (2) **Nothing is taken out of a copy; the copy is made from what may be known.** New ids for hidden cards, because a library id is the card's place in the deck list. They begin at 30,000,000, not at a billion as the walkthrough had it: ids of replacements are made from an object's id times 64 and must fit a whole number.
  (3) **The log is a public extract**, so none of its readers has to be trusted. A card that went from a public zone to a hidden one stays in it without its new id: what it last was is public (608.2h).
  (4) **The database is made for the game:** what the seat may know and what the guess names, closed over tokens, Adventures, back faces and prepare spells. A name the real game alone knows is refused like one nobody knows.
  (5) A card nobody guessed is blank: no cost, no types, never castable. (6) State-based actions aren't looked through again after a mere pass (704.3): the check reads the state alone. (7) A lone permanent's own "dies" and "leaves" abilities are looked for in the state before it left, as a group's were (603.10a).
  Limits: no copy yet; no play-ahead from inside a cast or a resolution.
- 2027-01-01 (0.3.93, no schema change) — **D129.** *An imagined game is copied at any question (ruling ENGINE-2027-01-01-play-ahead-copies; walkthrough §5, §6.3).*
  (1) **A copy is the same engine with its own lists.** States, events, questions and the staging records never change (I2, I3, I18), so both hold the same ones; five fields change in place and are cloned with their lists: the log, the slot of a waiting replacement, the batch of state-based actions, the trigger group, the damage carried from the first-strike step.
  (2) **`CopiedFieldTable` names every field,** with no default, so a new one is decided on. A test walks the types a shared field can hold and fails on a list, table, array or settable member nobody has looked at. (3) Kept answers (`_known`, `_noTargets`, `_boardMana`) start empty in the copy. (4) No loops are proposed in an imagined game, so `_loop` and `_marks` are empty, not cloned as the walkthrough had it.
  (5) A guess that names a card its own Definitions hold as unsupported is refused by name; before, it was offered and refused at the cast.
  Limits: one thread for an imagined game and its copies until the statics have been looked through (the next slice); only an imagined game is copied, never the real one.
- 2027-01-01 (0.3.94, no schema change) — **D130.** *Copies of imagined games are played on several threads (ruling ENGINE-2027-01-01-play-ahead-threads; walkthrough §6.4, §7).*
  (1) **No engine code changed for it.** Copies share only what never changes, and what is kept beside it: tables per state, each filled under a lock or with answers made whole and then set. Two threads may work the same answer out twice, never see half of one.
  (2) **Everything that changes stands in a table with its reason** (`ImagineThreadTests`): `ChangingStatics` for statics, found by reflection and by who writes them in the engine's own code; `ChangingObjects` for classes whose objects change after they are made. A new one fails a test. Every other static is compared before and after the games.
  (3) **The three test counters stay** (`TokenGroups.TestLooked`, `TestShared`, `EffectHooks.TestLayerAnswers`): all threads write them, and with and without is the same time on four threads.
  (4) **`play-ahead-cost`** measures a try: recorded answers given to fresh copies, one thread and four. Goal 0.02 ms an answer on four; measured 0.0215. Nearly three quarters of the time is one thing: each check of state-based actions sorts out every object of the game (the report has the profile).
  Limits: one game on one thread at a time, `Copy` excepted; `Imagine` and the real game on the thread that plays it.
- 2027-01-01 (0.3.95, no schema change) — **D131.** *A preview of the top of the stack, and a faster check of state-based actions (ruling ENGINE-2027-01-01-stack-preview).*
  (1) **The check looks at new objects only** for 704.5d and 704.6d: an object that changes zones gets a new id (400.7), so what the last check that found nothing (`_sbaClean`) didn't have has an id made since. The full walk stays beside it as a debug check. A state set by hand (`TestFork`) has no clean check yet.
  (2) **Same items** are alike as written on the stack, and come from the same ability of the card. Whatever a resolution reads of a trigger stands in its item, so a cause that is only in the log may differ. The source may differ only for a fixed gain or loss of life, tokens or a draw, which never read it. A spell is the same as none.
  (3) **The run** is the combat preview's sandbox with everybody passing, item by item. A question to a player, a hidden card, chance or another item on top stops it before that item; a loss stops it after. The numbers are those after the last item that could be told (`Resolved`).
  (4) **Hidden reads are known before they happen**, from the item's effects: with blanks in place of hidden cards, a spell that casts from a hand would ask nothing and look certain. A draw is run: the number of cards is certain, the cards are not, so it isn't complete.
  (5) **New triggers wait** and are counted in `Waiting`. If one comes before the last item asked for, the preview isn't complete: in the game it resolves first.
  Limits: nothing else a resolution changes is told (tapped, damage, power, mana); identical triggers of different sources that deal damage are separate runs.
- 2027-01-01 (0.3.96, v0.51) — **D132.** *Two or three effects that each work alone, in one ability (608.2b-c, 601.2c, 603.3d; ruling ENGINE-2027-01-01-effect-lists).*
  (1) **No list of pairs.** A list is taken when the table (`ComposedEffects.Table`) has each effect, the checker takes each of them alone in that place, and all that choose a target have the same one. The manifest says it once (`v06.composedEffects`, I12); its own reader judges "alone" by asking itself.
  (2) **The target is chosen once and checked once**, as the ability begins to resolve. Gone or no longer fitting: nothing happens. Later effects are about that permanent and don't ask its description again (608.2c).
  (3) **Asked last**, as D127: a list an older rule takes keeps its shape and its log (I13). "Alone" is judged with v0.50's words.
  (4) **Every selector rides whole** and one lowering serves the three kinds of ability; an effect on a described permanent is D127's own. A counterspell in a list takes the countered spell off the stack and goes on (`CounteredTail`).
  (5) **An activated list that adds mana must draw**, so that it is never a mana ability: those keep the shapes they have. (6) Snow is a word on the card (`IsSnow`); nothing asks for it.
  (7) `check-card` uses each such ability once and looks for every effect by itself, each player's life, and a text for the list.
  (8) "Can't attack", "can't block" and "can't be blocked" on a group were refused here; D133 (1) replaces that.
  Limits (O-93): no "you may", "if you do" or "unless" in such a list; no amount from the event; not in a mode; one target. An older spell list (D81) whose first effect chooses nothing and a later one a target is taken by the manifest and refused by the loader, as before.
- 2027-01-01 (0.3.97, v0.52) — **D133.** *Effects on every permanent a card describes, a rule on a group, proliferate and scry in every kind of ability (611.2c, 608.2c, 701.34a, 701.22a; ruling ENGINE-2027-01-01-groups-proliferate-modes).*
  (1) **A word that says what players may do with a group is a rule, not a word the creatures have** (`GroupRules`: `cant_attack`, `cant_block`, `cant_be_blocked`): a continuous effect entry of node `groupRule` with the description and whose "you" it is, in no layer, read at each declaration (`Barred`). Every older rule that took such a word on a group goes the same way, whatever the file's version: the right behaviour comes before I13 here, and no supported card used one. "Loses all abilities" doesn't touch it. The screen shows it among the permanent's `Keywords`.
  (2) **One table** (`DescribedGroups.Table`, manifest `v06.describedGroups`), the road of D127: asked last, lowered to the runner's group effects. `destroyAll` is `destroy` on a group. `attacking: true` is taken beside the state.
  (3) **One sentence, one set** (`SameGroup`, `AbilityRun.GroupSet`): effects side by side in a list on the same group share the permanents the first one found. The same group again after something else isn't taken: one sentence or two can't be told.
  (4) **"Other" is measured from the permanent whose ability it is.** A spell doesn't take it, nor does a list that also has a target ("Put two counters on target creature. Other creatures you control get +1/+1"): there it means other than the one named before.
  (5) In lists (D132): a group for `destroy`, `tap` and `untap`, and `proliferate`, from v0.52 on (`onSince`). "Alone" is judged with v0.52's words in such a file. A named counter on a group in a list (taken since D132) keeps its kind (122.1); it was put as +1/+1.
  Limits (O-94): (4), two cards (Exhilarating Elocution, In Oketra's Name); counters of other kinds on a group; "you may"; not in a mode; no mass return or exile. A rule of a player who has left the game goes on until the turn ends.
- 2027-01-01 (0.3.98, v0.53) — **D134.** *A mode takes what a spell takes (700.2, 608.2b-c, 704.3; ruling ENGINE-2027-01-01-modes-players, first part).*
  (1) A mode is judged as the ordinary spell it is alone (D95), so from v0.53 on it asks the same tables: one effect on a described permanent or group (D127, D133) and two or three effects together (D132). Nothing lists modes. The manifest says it once, `v06.modes.effectsSince`.
  (2) **Asked last:** what a mode took until v0.52 is judged with v0.52's words (`V06Checker.Older`) and keeps its shape and its log (I13). A spell with overload or a gift is read as a mode too, and gets the same.
  (3) A mode is always a list, so the table of D132 takes one effect there (`minEffectsInMode`): "counter target spell", "3 damage to each player".
  (4) Two things new in any list of D132, from v0.53 on: `search` of your own library in a spell (row `since`), and a token's own `abilities` (`slotsSince`): a Clue or a Food as the compiler writes it.
  (5) No rule of play changed: each mode already had its own targets, its own check (608.2b) and its own run, and state-based actions wait for the whole spell. "One sentence, one set" (D133 (3)) is made per mode.
  Limits (O-95): spells only (`effectsKinds`): not a mode of an activated ability, nor another ability of a card whose spell is modal; no modal triggers; `search` beside a target's effect isn't tried apart by `check-card`.
