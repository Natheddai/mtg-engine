# Walkthrough — the command zone (Commander variant, CR 903)

Ruling 9919ea8 ("Next: the command zone (walkthrough only; stop before code)"). Engine 0.3.22, DSL schema v0.17, CR pin
`docs/cr/MagicCompRules_20261106.txt`. Docs only; no code until a ruling approves this.

Commit path: this design touches `AppendReplaced`, `ReplacementEngine` (a new rules-made candidate, a pass that can stop
for an answer), the SBA module, `Costs`, two new decision types and several event shapes. Every invariant is read with it;
the ones it bends are named where they bend.

## 0. What exists today, and what doesn't fit

- **A commander is a name, not a card.** `NewGameOptions.CommanderDefIds` / `PartnerDefIds` (D1) store a definition id
  per player (`PlayerState.CommanderDefId` / `PartnerDefId`). Readers: `ControlsCommander` (`Engine.cs`), `WhileHolds`
  (`Effects.cs`, statics and replacements), `CommanderIdentity` (INT-7, `addManaIdentity`). The commander card, if a test
  includes it, sits in the library like any card. There is no command-zone casting and no commander damage.
- `Zone.Command` and `GameState.Command` exist (reserved, always empty); `ApplyPlayerGone` already removes a leaver's
  command-zone objects. The loader accepts `command` as a replacement zone name.
- Life is hard-coded to 20 in the `GameCreatedEvent` applier.

Three things in the ruling don't fit the engine as built; I say so rather than bend them:

1. **"Since the last time SBAs were checked" (704.6d) can't be read from the log.** A check that performs nothing logs
   nothing, so no fact marks the check boundary. §3.1 adds one small fact (a declined offer) instead of logging every check.
2. **The replacement pass can't stop for a question.** 903.9b is a "may" (an owner's yes/no), and 616.1 lets it become
   applicable part-way through a chain (616.2). Today `Apply`/`ApplyOrdered` are pure single passes whose only question is
   the order, asked before the pass. §3.2 lets the pass end with "needs an answer" and stages the answers as inputs.
3. **Today's "controls a commander" is "controls *your* designated commander", by definition id.** 903.3d says "a
   permanent on the battlefield that is a commander" — any player's, and only the card (§5). The def-id reading also matches
   a token copy or a Clone copying the commander. Command-zone games read the card; the old reading stays for the old mode
   (§5, Q1).

So two modes coexist: **name mode** (today's `CommanderDefIds`, unchanged, every existing test and golden log) and
**command-zone mode** (new: commander cards exist as objects). Only command-zone mode has the rules below.

## 1. Setup (903.6, 903.7, 702.124b)

> 903.6. At the start of the game, each player puts their commander from their deck face up into the command zone. Then
> each player shuffles the remaining cards of their deck so that the cards are in a random order. Those cards become the
> player's library.
>
> 903.7. Once the starting player has been determined, each player sets their life total to 40 and draws a hand of seven
> cards.
>
> 702.124b … Both commanders begin the game in the command zone.

- **Options:** `NewGameOptions.CommandZone` — per player, 0–2 definition ids (the commander cards), and
  `StartingLife` (default 20; a commander-zone game passes 40). The decklists are the rest of each deck (the 99 or 98).
  Two commanders max (702.124g); deck legality (903.5, which pairs may partner, 702.124f–m) is not checked (§8).
- **Event:** `GameCreatedEvent` gains two optional fields, both omitted when absent so old logs keep their bytes and hash:
  `CommandZone` (`List<List<string>>?`) and `StartingLife` (`int?`). The applier creates each listed card as an object in
  `Zone.Command` (ids allocated after the libraries, in seat then list order, watermark-checked as today, I3) and sets life
  to the stated value. It also fills `CommanderDefId`/`PartnerDefId` from the list, so INT-7 identity reads keep working.
  No rules logic in the applier: it places what the event states (I4).
- **Commander identity (903.3):** the new object field `GameObject.CommanderKey` (`int?`, serialized only when set) is the
  id the card got in the command zone at setup. It is an attribute of the card, so it survives zone changes: the two sites
  that build a moved object and already carry `IsToken` (`MoveZone`, `RebuildProposed`) carry it the same way. Nothing else
  sets it: a token, a token copy, a spell copy and a Clone are new objects without it. The key is how the tax (§2) and the
  damage (§4) count "per commander card, not per object" (400.7: each zone change is a new object).
- Order at `NewGame`: created event (commanders in the command zone), shuffles, draws of seven, mulligans, as today.

## 2. Casting from the command zone; the tax (903.8, 601.2f, 702.124d)

> 903.8. A player may cast a commander they own from the command zone. A commander cast from the command zone costs an
> additional {2} for each previous time the player casting it has cast it from the command zone that game. This additional
> cost is informally known as the "commander tax."
>
> 601.2f … The total cost is the mana cost or alternative cost (as determined in rule 601.2b), plus all additional costs and
> cost increases, and minus all cost reductions. … If the mana component of the total cost is reduced to nothing by cost
> reduction effects, it is considered to be {0}. …

- **Offer:** `AvailableActions` lists, for the priority player, each object in `State.Command` they own with a
  `CommanderKey` whose definition passes `CastableNow` (normal timing, 903.8). The action is the existing `CastSpell` with
  that object id, as the exile permission does (716.3d); no new action type. `BeginCast` accepts a command-zone object on
  the same terms (owner, key) and rejects anyone else's by name (I15).
- **The move:** command zone → stack through `MoveZone` (routed, as a cast from hand is).
- **The tax is an additional cost, inside `Costs` (I11):** `Costs.SpellTotal` gains the cast's source zone (and the key).
  When it is the command zone, `Costs` adds `{2} × casts` as a generic additional cost **after the base and before the
  increases and reductions** (the slot the cost-modifier walkthrough reserved, §3 there), so the existing floor applies to
  the sum and a generic reduction can lower the tax. Ward stays last. The total is locked at the payment request as today
  (`LockedCost`). Reading the count: `Costs.CommanderTax(state, caster, key)`; nothing else multiplies it.
- **Counting:** `PlayerState.CommanderCasts` (`ImmutableList<CommanderCount(int Key, int Casts)>?`, null when empty) on the
  **casting** player (903.8 counts "the player casting it"; only the owner can, so it is the owner today). `SpellCastEvent`
  gains `FromCommandZone` (bool, written only when true); its applier adds 1 for the stack object's key. A mechanical fold
  of a stated fact (I3/I4). Two commanders have two keys, so two counts (702.124d). A commander cast from hand (it went there
  because the owner declined 903.9b) costs no tax and adds no count. A countered commander still counted (it was cast).
- **Pin (Pearl Medallion):** a white commander with mana cost {W} and tax {2} under Pearl Medallion costs **{1}{W}**. If the
  reduction ran before the tax, the {1} would be lost to the floor and it would cost {2}{W}; that is the ablation
  (`Costs.Ablation.TaxAfterReductions`). A {2}{W} commander would not tell the orders apart, so the test uses {W}.

## 3. Going back to the command zone

> 704.6d In a Commander game, if a commander is in a graveyard or in exile and that object was put into that zone since the
> last time state-based actions were checked, its owner may put it into the command zone.
>
> 903.9b If a commander would be put into its owner's hand or library from anywhere, its owner may put it into the command
> zone instead. This replacement effect may apply more than once to the same event. This is an exception to rule 614.5.

One new decision type serves both: `CommanderZoneChoiceRequest(RequestId, PlayerIndex = owner, ObjectId, Rule = "704.6d"
| "903.9b", Description)` → `CommanderZoneChoiceResponse(RequestId, PlayerIndex, bool ToCommandZone)`. The answer is logged
as `DecisionLoggedEvent` after the facts it produced (I8, I18). The leave path treats it like any request addressed to a
player (D52).

### 3.1 The state-based choice (704.6d) — the SBA module (I11)

- **Who is offered:** in `RunSbaOnce`'s gather, every object in a graveyard or exile with a `CommanderKey` whose owner is
  alive and whose `CommanderReturnDeclined` flag is not set. "Put there since the last check" equals "not yet offered at a
  check": every check offers every such object, and an object put there by a check's own batch is offered by the repeat
  check 704.3 requires. The flag is on the object, so the next zone change clears it (a new object).
- **Asking:** before the batch commits, the gather raises one request per offered object, owners in APNAP order (101.4),
  objects in id order. Nothing is committed while asking; the answers are staged inputs (`PendingCommanderChoices`, like
  `_cast`), and each resume re-runs the gather on live state with the answers so far (I18). The INT-1 mark (`_sbaMark`)
  survives this pause the same way it survives a 616.1 pause.
- **Performing:** a "yes" is a member move of the batch (graveyard/exile → command, reason `704.6d`), in the same single
  event as the other SBAs (704.3; `StateBasedActionsEvent` lists it), routed through `AppendReplaced` like every member move
  (I6). A "no" is a new fact, `CommanderReturnDeclinedEvent(Seq, ObjectId)`, which sets the flag. A decline is not an action: a check where only "no"s happen performed nothing, logs no batch
  marker, and isn't repeated for them (704.3).
- "Dies" still happened: the move to the graveyard committed and its triggers were queued (603.10a); 704.6d moves it on
  afterwards.

### 3.2 The replacement (903.9b) — `ReplacementEngine` / `ReplacementOrder` (I11)

- **A rules-made candidate, never stored.** Like C1's self entries (D41), `CandidatesFor` synthesises it when the proposed
  event takes an object with a `CommanderKey` to its owner's hand or library (an `ObjectMovedZoneEvent`; draws: Q3). Id:
  the self-entry encoding with ability index 62, `-(OldObjectId·64 + 63)`, so `DecodeSelfEntryId` still decodes it and it
  can't collide with stored ids. Index 62 becomes reserved: the self-entry loop's bound drops from 63 to 62 (no
  card comes near 62 replacement abilities). Kind `commanderReturn`, effect: destination becomes `Zone.Command`. Presented after the
  stored entries (C1 self entries never coexist: they need a battlefield destination).
- **Who orders, who answers.** The 616.1 order goes to the affected object's controller, or its owner if it has none
  (unchanged, `AffectedPlayerOf`). The yes/no is the **owner's** (903.9b), asked when the pass reaches the candidate.
  Usually they are the same player; they differ for a stolen commander being bounced (Q2).
- **The pass can end with "needs an answer".** `Apply` and `ApplyOrdered` take the answers given so far
  (`ImmutableArray<bool>`); `ReplacementOutcome` gains `NeedsCommanderAnswer` (owner, object). When the pass reaches the
  candidate and no answer is left, it returns that and the engine commits nothing: it stages the usual resume record
  (`MoveResume`, inputs only, with the order and the answers) and raises the owner's request. Each answer re-runs the pass
  from the rebuilt base event on live state (I18). The fast path keeps its shape: 0 candidates commit inline; 1 candidate
  that is 903.9b stages and asks (a "may" is a decision, I8); 1 stored candidate commits inline as today. ≥2 candidates ask
  for the order first, then the owner when the pass reaches 903.9b.
- **"May apply more than once" (614.5 exception, 616.2).** After the ordered pass, a post-pass (beside
  `ApplyRemainingSelfEntries`) repeats: if the event now takes the commander to its owner's hand or library and the owner
  has not said no for this event, offer 903.9b; then apply the stored entries that haven't applied and now match, in
  presentation order (as D42 does for self entries, no order choice). It stops when nothing changes or on a "no". This
  covers both a later redirect into the hand (graveyard → hand "instead") and a stored entry moving it out of the command
  zone again. 903.9b is never added to the 614.5 exclusion set.
- **Termination:** each stored entry applies at most once per event (614.5, the existing exclusion), and 903.9b can only
  apply again after a stored entry changed the event since its last application. So a chain is at most `2n + 1`
  applications for `n` stored entries; the depth cap stays as the backstop. No token routing is involved (I19 untouched).
- **Both orders (616.1):** with a stored entry "if a card would be put into a hand from the battlefield, exile it instead"
  (test data) and a bounce of a commander: 903.9b first → command zone, and the exile entry no longer matches; the entry
  first → exile, 903.9b no longer applies, and 704.6d offers it at the next check. Both orders get a test with replay.
- **Leave paths:** a staged 903.9b request whose owner left is dropped and its subject rebuilds as nothing (D52, I18). A
  request to a player who stays is kept and re-raised.

## 4. Commander damage (704.6c, 903.10a, 702.124d)

> 903.10a A player who's been dealt 21 or more combat damage by the same commander over the course of the game loses the
> game. (This is a state-based action. See rule 704.)

- **Recorded on the event (I3):** `DamageDealtEvent` gains `CommanderKey` (`int?`, written only when set), stated by the
  engine from the source when it builds the event (and rebuilt at a `DamageResume` from the live source, I18). Combat
  damage only; a key on non-combat damage is a programmer error (`ValidateState`).
- **Folded into state (I4):** `PlayerState.CommanderDamage` (`ImmutableList<CommanderDamageTaken(int Key, int Owner, int
  Amount)>?`, null when empty) on the recipient. The applier adds `Amount` when the event is combat, has a key and a player
  recipient. The amount is the one that committed, after prevention and other replacements. Damage redirected to a
  permanent records nothing.
- **The SBA (I11):** `RunSbaOnce` adds the loss "704.6c: 21 combat damage from one commander" for a player with any entry
  ≥ 21, beside 704.5a/b, losses in seat order as today. Entries whose key's owner has left don't count (§6, Q4).
- A commander copying another creature still has its key and counts; a token copy of a commander has none and doesn't
  (903.3). A stolen commander that hits its owner counts (the damage is by that commander).

## 5. What a commander is (903.3, 903.3d)

> 903.3 … This designation is not a characteristic of the object represented by the card; rather, it is an attribute of the
> card itself. The card retains this designation even when it changes zones. … A permanent that's copying a commander …
> is not a commander.
>
> 903.3d If an effect refers to controlling a commander, it refers to a permanent on the battlefield that is a commander. …

- In command-zone mode, `ControlsCommander(p)` and `WhileHolds`'s commander arm read "p controls (I23) a battlefield
  permanent with a `CommanderKey`" — any player's commander (903.3d says "a commander"), never a copy. One helper,
  `EffectHooks.IsCommander(o)` (`o.CommanderKey != null`), used by both, so the two readers can't drift.
- In name mode both keep today's def-id reading, byte for byte (no existing log changes).
- `CommanderIdentity` (INT-7) keeps reading the def ids, which command-zone mode fills from the setup list (903.4a: the
  identity "established for that card as the game began").

## 6. Leaving (800.4a)

> 800.4a When a player leaves the game, all objects (see rule 109) owned by that player leave the game …

- Already true: `ApplyPlayerGone` removes every object the leaver owns, including command-zone objects and a commander
  another player controls. No change to that applier.
- Their tax counts sit on their own `PlayerState` and stop mattering with them. Damage records: the leaver's own records
  go with them; records that other players hold **from the leaver's commanders** stop counting toward 704.6c (the ruling's
  reading; I found no CR text that says so, Q4). They stay in state (a record is a fact of the past), the SBA ignores them.
- **The leave test must reach:** a leaver whose commander is (a) in the command zone, (b) on the battlefield under another
  player's control, (c) the subject of a pending 704.6d request, and (d) of a pending 903.9b request; (e) a 903.9b request
  addressed to a player who stays, while another player leaves (kept, re-raised); (f) a player holding 21 from the
  leaver's commander: after the leave the SBA does not make them lose (800.4a happens at once, not as an SBA).

## 7. Lists

- **New events:** `CommanderReturnDeclinedEvent`. **Changed (additive, omitted when default):** `GameCreatedEvent`
  (`CommandZone`, `StartingLife`), `SpellCastEvent` (`FromCommandZone`), `DamageDealtEvent` (`CommanderKey`). Event schema
  stays 2 (precedent: D1's `Partners`); old logs rebuild to the same hash.
- **New decision type:** `CommanderZoneChoiceRequest` / `CommanderZoneChoiceResponse`. `ReplacementOrderRequest` unchanged.
- **New state:** `GameObject.CommanderKey`, `GameObject.CommanderReturnDeclined`; `PlayerState.CommanderCasts`,
  `PlayerState.CommanderDamage`. All immutable (I2's walk covers them). Engine-only staging: `PendingCommanderChoices`;
  `ReplacementResume` records gain `CommanderAnswers`.
- **Card DSL schema / manifest:** no card-facing change (no new vocabulary; cards that name the command zone or the tax are
  out of scope). Schema stays v0.17; the capabilities diff should be the engine version only. Engine **0.3.23** (Q7).
- **`ValidateState` additions:** each key is held by at most one live object; a key only on a nontoken, non-copy object;
  `CommandZone` objects all have keys; tax counts equal the logged command-zone casts; damage records equal the logged keyed
  combat damage; no key on non-combat damage.
- **Ablations (each shown failing):** tax after reductions; tax counted per object (lost on a zone change); key not carried
  by `MoveZone`; 903.9b added to the exclusion set (no second application); 704.6d without the decline flag (offered at
  every check); 704.6c counting non-combat damage; "controls a commander" by def id in command-zone mode (a token copy
  counts).
- **Fuzz reach counters:** `cmdCast`, `cmdTax` (tax > 0 paid), `ret704_6d`, `ret903_9b`, `cmdDeclined`, `cmdDamage21`.
  Command-zone games need commander cards in the pool (legendary creatures from the existing pools) and 40 life. Q6 asks
  whether they join the 1000 games or run as an extra arm. If random play doesn't reach a 21-damage loss, I'll report it
  and pin it by scenario, not bias the policy.
- **Scenario tests (each calls `FuzzTests.ValidateState` and asserts replay-from-log equality):** setup (two commanders in
  the command zone, 40 life, 7 cards, libraries without them); cast from the command zone at sorcery speed only; tax 0 → {2}
  → {4} across a death (704.6d yes) and a bounce (903.9b yes); two commanders, two counts; Pearl Medallion {1}{W}; 704.6d
  "no" then never offered again until it moves; dies trigger plus 704.6d; 903.9b fast path (one candidate asks), both
  orders with a stored hand→exile entry, a graveyard→hand redirect making 903.9b newly applicable, a library tuck; stolen
  commander bounced (controller orders, owner answers); 21 combat damage across a zone change, non-combat damage not
  counted, a token copy's damage not counted, two commanders counted apart; "controls a commander" true for a stolen
  commander and false for a Clone of one; leave cases (§6).

## 8. Out of scope

Deck construction (903.5, 903.3a, partner legality 702.124f–m), Brawl (903.12), Commander Draft (903.13), cards brought
from outside the game (903.11), melded and merged commanders (903.3b–c, 903.9c), face-down commanders, "your commander"
characteristics (903.3e), multiplayer mulligan rules (103.5c), and every card that refers to the command zone, the tax or
commander damage (later, as data).

## 9. Open questions for the reviewer

- **Q1 (903.3d):** "controls a commander" in command-zone mode means any player's commander, per the CR text. Today's
  reading is your own designated one. Confirm, with a card ruling if one exists (e.g. on Fierce Guardianship).
- **Q2 (616.1 vs 903.9b):** when a stolen commander would go to its owner's hand, its controller orders the replacements and
  its owner answers the "may" when 903.9b's turn comes. Confirm the split, or name the source that gives both to one player.
- **Q3 (903.9b, 121.1):** a draw puts the top card into the hand. Does 903.9b replace drawing a commander that's in the
  library (after the owner let it be tucked)? The design covers zone moves only; draws would need the draw arm too.
- **Q4 (800.4a):** the ruling says a leaver's commander damage records stop mattering. 800.4a doesn't say so. A source, or
  record it as a declared approximation.
- **Q5 (903.9b):** a "no" ends 903.9b for that event, even if a later replacement changes the event to hand or library
  again. Confirm.
- **Q6 (fuzz):** command-zone games mixed into the 1000 (changes every game's bytes from that seed on), or an extra arm of
  its own seeds (the 1000 stay as they are)? I propose the extra arm.
- **Q7 (version):** 0.3.23 (all additive, as earlier slices), or 0.4.0 for a new game mode?
