# Walkthrough — Adventurer cards (CR 716), aimed at Bofur and Glóin

Ruling f5a33fc E2. Docs only: **no code until this is approved.** Base: engine 0.3.12 (slice E1).
Scope: adventurer cards only (CR 716). Out of scope: preparation cards (CR 723) and transforming double-faced cards (CR 712).
Questions for the reviewer are marked **Q**. Sources: level 1 = CR 2026-11-06 (`docs/cr/MagicCompRules_20261106.txt`);
level 2 = Wizards' release-notes rulings, dated 2026-06-29, printed on both cards (seen through third-party card pages, so
**the reviewer sources them**: Scryfall pages for Bofur, Reliable Guardian // Concerted Care and Glóin the Mighty // Easy
Pickings, The Hobbit).

## 0. The two cards, and what they need besides Adventure
- **Bofur, Reliable Guardian** {W}, Legendary Creature — Dwarf Scout 1/1, lifelink. **Concerted Care** {1}{W}, Instant —
  Adventure: target artifact or creature you control gains hexproof and indestructible until end of turn.
- **Glóin the Mighty** {3}{R}, Legendary Creature — Dwarf Warrior 4/3: at the beginning of your first main phase, add {R}{R}.
  **Easy Pickings** {2}{R}, Sorcery — Adventure: 1 damage to each creature your opponents control.

Besides the Adventure mechanics, these need vocabulary the engine doesn't have yet (each is ordinary slice work, none on the
walkthrough list):
1. `grantKeyword` as a **spell** effect (today activated only), with a target "artifact or creature you control" and two
   keywords, until end of turn (layer 6, a resolution-created effect, 611.2c).
2. `damage` to **each creature your opponents control** as a spell (today `spellTriples` has player sets and single targets).
3. A **step trigger "your first main phase"** (505.1a: only the first main phase is precombat), and `addMana` as a
   **triggered** effect. It isn't a mana ability (605.1b: a triggered mana ability must trigger from an activated mana ability or from mana being added), so it
   uses the stack; the {R}{R} then lasts until the phase ends (106.4, pinned by `Test_106_4_ManaSurvivesPassesAndResolution_WithinStep`).

**Q1.** One slice for Adventure + these three, or Adventure first with test cards (my plan: Adventure first; the three
vocabulary items as a following slice, so Bofur and Glóin load only when both are in).

## 1. Representation (schema v0.13, I13)
- A new optional card field **`adventure`** (since 0.13), only with `"layout": "adventure"` (today `adventure` is in
  `layoutsDefinedNotImplemented`; it becomes implemented): `{ name, manaCost, types: ["Instant"] | ["Sorcery"], subtypes:
  ["Adventure"], text, spell: {targets, effects} }`. The checker judges `adventure.spell` exactly as a top-level `spell`
  (the `spell` ability kind, `spellTriples`). The card's own fields stay the normal characteristics (716.2). Constraints:
  the normal card must be a permanent card (every printed adventurer is a creature; **Q2**: restrict to Creature for now?),
  and `adventure` takes no `abilities` other than its spell.
- Loader: `CardDefinition.Adventure` is a second `CardDefinition` (id `<id>::adventure`), parsed by the same path as any
  spell (I9, data only). 716.2c: one card. Library, hand, graveyard and battlefield counts are unchanged.
- **Which characteristics apply** (716.4): the normal ones in every zone, and on the stack when not cast as an Adventure;
  the alternative ones only on the stack as an Adventure (716.3b). Stored as one flag on the stack object:
  `GameObject.AsAdventure` (serialized only when true, so older logs keep their hash), set by the cast event.
- Reads: `EffectHooks.TryEffectiveDef` (the characteristics view, I21) returns `def.Adventure` when the object is on the
  stack with `AsAdventure`. Copiable values (716.2b): a copy effect copies the definition, so the `Adventure` member comes
  with it; nothing new for layer 1. **This touches the layer entry point** (`TryEffectiveDef` feeds `LayerOf`) — named on
  the walkthrough list, §6.
- "Has an Adventure" (716.2a) and choosing a card name (716.5): no shipped effect refers to either. A selector field
  `hasAdventure` is deferred; nothing is added.

## 2. Casting as an Adventure (716.3, 716.3a, 601.2)
- **Offer.** For an adventurer card in hand, `PriorityActionRequest.Available` lists `CastSpell` (the creature) and a new
  `CastAdventure` action (same object id), each when its own characteristics allow it (716.3a: timing from the Adventure's
  type, so Concerted Care is offered at instant speed; costs and targets from the Adventure). **New `PriorityActionType`
  value: a decision-type change** (§6).
- **Cast.** As `CastSpell`, with the Adventure's cost, targets and effect. `SpellCastEvent` gains an optional
  `AsAdventure` (omitted when false); the applier sets the flag on the stack object. `EventSchema` stays 2 (additive, as
  D43). The mana value, colors and name on the stack are the Adventure's (716.3b; ruling: "use the alternative
  characteristics and ignore all of the card's normal characteristics").
- Casting as an Adventure is not an alternative cost (ruling, level 2), so nothing in cost handling changes.

## 3. Leaving the stack (716.3d)
- **Resolves:** the Adventure's effect runs, then, as the final part of resolution (608.2n), the card goes to **exile**
  instead of the graveyard (716.3d). This is a rule changing the destination, not a replacement effect: the card was never
  going to the graveyard, so a "would be put into a graveyard" replacement doesn't apply to it. Implementation: the
  resolution caller of `MoveSpellToGraveyardOrCeasePausable` passes `Zone.Exile` for an `AsAdventure` spell (a destination
  parameter; the other eleven callers keep the graveyard). The move still goes through `MoveZone`/`AppendReplaced`, so a
  replacement of the exile move would apply. **Touches `AppendReplaced` callers and `ResolveSpellTail`** (§6).
- **Countered, fizzles (608.2b), or leaves another way** (moved by an effect): the normal destination; no exile, no
  permission (level 2: "If an Adventure spell leaves the stack in any way other than resolving ... that card won't be exiled
  and the spell's controller won't be able to cast it as a permanent later").
- **Permission** (716.3d): "for as long as that card remains exiled, that player may play it." Recorded at the move as
  state: `GameState.ExilePermissions` entries `{ObjectId (the new exile id, 400.7), Player (the spell's controller as it
  resolved), Rule "716.3d"}`, created by a new fact `PlayPermissionGrantedEvent` right after the move. It ends when the
  object leaves exile: a new object (400.7) has no entry, and the stale entry is removed by the applier of the move out of
  exile (pure list maintenance). The permission is the controller's, not the owner's (716.3d "that player"; matters with
  control changes of spells — none shipped).
- **Playing it from exile:** `Available` lists `CastSpell` for that exile object to that player, with the normal
  characteristics and normal timing (a creature: sorcery speed, 117.1a); never `CastAdventure` from this permission
  (716.3d). It's cast as usual (601.2a moves it to the stack). An adventurer card exiled by any other effect gives no
  permission (level 2 ruling).
- 716.3d says "play": for these cards it means cast (they're not lands).

## 4. Copies, and Adventure spells moved by other effects
- **Copy of an Adventure spell** (716.3c): `SpellCopiedEvent` copies `AsAdventure` with the stack object, so the copy has
  the alternative characteristics. At resolution the copy, per I17 and 707.10a / 704.5e, ceases to exist instead of moving:
  the engine already skips the move for `IsCopy`. Level 2 ruling: the copy "is exiled as it resolves" and then ceases as a
  state-based action, so it can't be cast. The engine's shortcut (cease without the exile step) is the existing I17 model;
  the observable difference is a "card is put into exile" event for the copy. **Q3**: accept I17's shortcut here as a
  declared approximation (no shipped trigger watches exile), or model the exile-then-cease?
- **A permanent that is a copy of an object with an Adventure** has an Adventure too (716.2b; level 2: if it changes zones it
  ceases to exist as a token, or stops being a copy, so it can't be cast as an Adventure). Nothing to add: the copy entry
  retires on the zone change, and a token ceases (704.5d, slice E1).
- **An Adventure spell moved by another effect** (none shipped: no "return target spell to hand"): §3's normal destination.
- **Countered by a spell:** `CounterTargetSpell` already calls `MoveSpellToGraveyardOrCeasePausable` with the graveyard; it
  keeps doing so.

## 5. 616.1 interactions
- The 716.3d exile move goes through `AppendReplaced`, so with two replacements that apply to "a card would be exiled" the
  616.1 order choice applies. No shipped replacement replaces an exile move (the shipped `instead moveZone` replaces dies
  and zone changes into a graveyard), so the both-orders test uses two test replacements on a stack->exile move (zone change
  scope) and checks the permission follows the card to wherever it ends up only if it ends in exile.
- Glóin's mana trigger and Bofur's lifelink have no 616.1 interaction.

## 6. Walkthrough-list touches (CLAUDE.md), each named
1. **Decision types:** new `PriorityActionType.CastAdventure` (request + response). Additive; existing logs unchanged.
2. **`AppendReplaced` / pause-resume staging:** the resolution caller of `MoveSpellToGraveyardOrCeasePausable` gains a
   destination; `ResolveSpellTail` carries it (`SpellObjectIdToMove` plus `MoveTo`, default graveyard), so a 616.1 pause on
   the exile move resumes to exile. The permission fact is emitted by the tail after the move commits (I18: computed from the
   committed move's new id, fresh at resume).
3. **Layers:** `TryEffectiveDef` returns the Adventure definition for an `AsAdventure` stack object (§1). `LayerOf` and
   `DependencyOrder` are unchanged.
4. **Copy effects:** `SpellCopiedEvent` copies `AsAdventure` (§4). No change to copy commits for permanents.
5. **Instead emissions, `ReplacementEngine`/`ReplacementOrder`:** none.

## 7. Tests (all with `ValidateState` + replay equality)
- Load: v0.13 adventurer card (a test creature // test instant); rejected in 0.12 (`adventure` since 0.13); oracle agrees.
- Offer: in hand, both actions listed; the Adventure at instant speed when it's an instant, the creature at sorcery speed.
- Cast as Adventure: the stack object's name, mana value and colors are the Adventure's (716.3b); in hand and graveyard the
  card's are the creature's (716.4).
- Resolve: the card is in exile, a permission for its controller; cast the creature from exile; it enters the battlefield.
  Cannot cast it as an Adventure from exile (716.3d).
- Countered: graveyard, no permission. Fizzled (target gone): graveyard, no permission.
- Permission ends: the exiled card leaves exile by another effect (test effect), no `CastSpell` offered.
- Copy (716.3c): the copy has the Adventure's characteristics and leaves nothing behind; no permission.
- 616.1 both orders on the stack->exile move (§5).
- Ablations: exile destination off (card goes to the graveyard; the resolve test fails); permission not granted (the cast-from-
  exile test fails); `AsAdventure` ignored by `TryEffectiveDef` (the 716.3b test fails).

## 8. Sources per point
| Point | Source |
|---|---|
| Alternative characteristics, one card | CR 716.2, 716.2b, 716.2c (level 1) |
| Choose normal or Adventure; evaluate only the alternative | CR 716.3, 716.3a (1) |
| On the stack only the alternative; everywhere else the normal | CR 716.3b, 716.4 (1) |
| Resolve to exile; permission while exiled; not again as Adventure | CR 716.3d (1) |
| Countered or other leaving: no exile, no permission | ruling 2026-06-29 (2) — **reviewer to fetch** |
| Exiled by another effect: no permission | ruling 2026-06-29 (2) — **reviewer to fetch** |
| Copy is an Adventure | CR 716.3c (1) |
| Copy exiled as it resolves, then ceases | ruling 2026-06-29 (2) + CR 707.10a / 704.5e (1) — **reviewer to fetch** |
| Not an alternative cost | ruling 2026-06-29 (2) — **reviewer to fetch** |
| Who holds the permission | CR 716.3d "that player" (1); **Q4**: if a ruling settles "controller vs owner", which one |
| Final part of resolution | CR 608.2n (1) |
| New object on a zone change | CR 400.7 (1) |
| Glóin's trigger is not a mana ability; first main phase | CR 605.1b, 505.1a (1) |
