# Walkthrough — Card batch 1: Equipment and keyword grants (protection first)

Status: **design only, no code.** For review before the build. Engine 0.3.35 / schema v0.24 → proposed 0.3.36 / v0.25.
Mandate: mtg-reviewer `REVIEWER_STATUS.md` Next item 1 and `notes/card-push-plan.md` (reviewer `main` `8b0034a`): one
engine PR for the batch, protection's walkthrough as its first commit, F1–F4 (`9907b3c-review`) and G1 (`d22ad47-review`)
folded in. **No batch ruling file exists in `rulings/engine/` yet**, so there was nothing to commit verbatim first; this
walkthrough is the PR's first commit and the batch stops here for its one walkthrough review (REVIEWER_START §3, T2).

**In plain terms:** 21 deck cards need a handful of general rules pieces, not 21 special cases. Protection is the big
one (it touches targeting, blocking, damage and Equipment falling off), so it is designed here in full. The rest are
smaller: shroud, "can't be blocked", landwalk, granting ward; "as long as …" conditions on static abilities; a static
ability that works from the graveyard (Anger); Equipment that gives a creature a whole ability, not just a keyword
(Wrench, Mirror Shield); "Equip legendary creature / commander / Human"; and triggers that give *another* creature a
keyword or a bonus (Atarka, Nagao, Celestial Armor). **Two cards are proposed to wait:** Blade of Selves (myriad needs
token copies entering attacking, its own slice) and The Reaver Cleaver's quoted trigger ("that many" is batch 5's
computed amounts, O-27). That makes 19 of 21 unlocked by this batch, if the compiler can write them.

## 1. Cards → features

| Card | Needs (§) |
|---|---|
| Akroma's Memorial | team grant: flying, first strike, vigilance, trample, haste (exist) + protection from black, from red (§3) |
| Hand of Honor | printed protection from black (§3); bushido exists |
| Commander's Plate | host +3/+3 (exists), protection from each colour outside commander identity (§3.6); equip commander (§7) |
| Lightning Greaves, Whispersilk Cloak | shroud (§4.1); can't be blocked (§4.2); haste exists |
| Trailblazer's Boots | nonbasic landwalk (§4.3) |
| Brotherhood Regalia | ward {2} grant (§4.4), host changeTypes + Assassin (§4.5), can't be blocked, equip legendary creature (§7) |
| Silver Shroud Costume | flash, enters-attach trigger (exists) + "that creature gains shroud until end of turn" (§8.3); can't be blocked |
| Celestial Armor | same as Silver Shroud with hexproof + indestructible (§8.3); host +2/+0 flying (exists) |
| Champion's Helm, Hero's Heirloom | static `while` "equipped creature is legendary" (§5.1) |
| Quick-Draw Katana | static `while` "during your turn" (§5.2, O-33) |
| Konda's Hatamoto | static on itself (`affected: self`) while "you control a legendary Samurai" (§5.3) |
| Anger | static from the graveyard (§6) while "you control a Mountain" (§5.3) |
| Dúnedain Blade | equip Human (§7) |
| Wrench | granted activated ability "{3}, {T}: Tap target creature" (§8.1) + a `tap` effect (§8.1) |
| Mirror Shield | hexproof (exists) + granted trigger "creature with deathtouch blocks or becomes blocked by this creature: destroy that creature" (§8.2) |
| Atarka, World Render | watcher "a Dragon you control attacks" (exists) → `grantKeyword` on the trigger object (§8.3) |
| Nagao, Bound by Honor | "Samurai creatures you control get +1/+1 until end of turn" in a trigger: a group pump, locked set (§8.4) |
| The Reaver Cleaver | +1/+1 trample (exists); quoted trigger needs "that many" (O-27) + Treasure in a trigger → **proposed: wait for batch 5** |
| Blade of Selves | myriad (702.116) → **proposed: own slice** (§10) |

## 2. Keywords with a parameter: one schema shape, one internal form

Today a keyword is a lowercase string (`Keywords`, `CardDefinition.Keywords`, `StaticDef.Keyword`), and layer 6
(`EffectiveKeywords`) is a set of strings with timestamp-ordered grants and removals. Ward is the only keyword with a
parameter and has its own card slot (`WardCost`, D29).

**Proposal (schema v0.25, additive minor, I13):**
- File shape. Printed: `{"kind":"keyword","keyword":"protection","from":{…}}` and `{"kind":"keyword","keyword":"landwalk",
  "walk":{…}}` (the existing `keyword` ability kind gains the two values). Granted: `grantKeyword` gains the same optional
  `from` / `walk` fields, and `keyword: "ward"` with `costs` (§4.4). Plain new names in `DslVocabulary.Keywords`:
  `shroud`, `cant_be_blocked` (named like the existing `cant_attack` / `cant_block`: a rules restriction carried on the
  keyword channel, so layer 6 grants and removes it the same way; declared, not a CR keyword).
- `from` (702.16a): `{"colors":["B","R"]}` (one protection instance per colour, 702.16g) or
  `{"quality":"colorsOutsideCommanderIdentity"}` (702.16h/i, §3.6). Nothing else in this batch; other qualities
  (card types, "everything", a player) are rejected by name.
- `walk` (702.14a/c): a selector over lands, position `landwalk`. "Nonbasic landwalk" needs "without the supertype"
  (702.14c), so `Selector` gains `notSupertypes` (the mirror of `notTypes`/`notSubtypes`).
- **Internal form:** a parameterised keyword is a canonical string, `protection:B`, `landwalk:<canonical selector JSON>`,
  `ward:{2}`. So `EffectiveKeywords`, `removeKeyword`, `removeAllAbilities`, `LayerOf` and the log shapes need no change:
  a grant is still one `grantKeyword` entry with a `Keyword` string. 702.16m/702.14e/702.18b (redundant instances) fall
  out of the set. Readers ask through three helpers in `EffectHooks`: `ProtectionsOf(obj)` (colours), `LandwalksOf(obj)`
  (selectors), `WardsOf(obj)` (costs; `EffectiveWard` reads it, §4.4).

## 3. Protection (702.16) — the commit-path part

One reader, `EffectHooks.ProtectionsOf(obj, state, cards)`: the colours `obj` has protection from now (layer 6,
after §3.6's expansion). A source "has the stated quality" when its colours (layer 5, `EffectiveColors`) include one.
Colourless sources never match a colour protection.

### 3.1 Targeting (702.16b) — one legality function for every target path
Today hexproof and ward are checked inline at three spell-target sites (`Engine.cs` ~2699, ~2748, ~2761); activated
targets have their own path; triggered targets use `TriggerTargetMatches` (O-30's "second legality path") and check
neither. New: `WhyUntargetable(GameObject o, int controller, SourceRef src)` in `Engine.cs`, returning a reason or null:
1. shroud (702.18a): any controller;
2. hexproof (702.11b): `Ctl(o, Protection) != controller` (existing I23 read);
3. protection (702.16b): the spell's colours, or the colours of the ability's source (LKI rules as §3.4).
Every target site calls it: spell offers and `ValidateTarget`, activated offers and validation (equip included),
`TriggerTargetMatches` at placement and at the 608.2b resolution recheck. Ward stays a cost read beside it (D29).
This partly closes O-30 (targeting reasons are one function; the selector paths stay two until O-30's own slice).

### 3.2 Equip and attach (702.16d, 704.5n)
`LegalEquipHost` (I20's single decider) adds: the host has no protection from a colour the Equipment has. So equip
resolution won't attach (701.3b) and the 704.5n gather unattaches an Equipment that becomes illegal (e.g. a red
Equipment on a creature that gains protection from red). No new writer of `AttachedEvent`. Auras (702.16c, 704.5m)
are out: there are no Auras yet (O-10); named in the report.

### 3.3 Blocking (702.16f) — one block-legality function
`LegalBlockers`, `CanFixMenace` and `ValidateBlock` each repeat the flying/reach test. New: `WhyCantBlock(blocker,
attacker, defender)` used by all three: flying/reach (702.9), `cant_be_blocked` (§4.2), landwalk (§4.3), protection
from a colour the blocker has (702.16f). Already-declared blocks are never undone (Celestial Armor / Silver Shroud
rulings, 509.1, 506.4); the check is only at declaration.

### 3.4 Damage (702.16e) — a rules-made prevention candidate in the replacement pass
702.16e is a prevention effect (615.1); like Frodo's "prevent all" (D63) it belongs in `ReplacementEngine` (I11), not
layers. But it is not a stored entry: grants come and go with layer 6 every read, so storing one would need created/
retired facts for every grant change. Instead, like 903.9b's commander return (`CommanderReturnId`, a rules-made
candidate with a reserved self-entry index), `ReplacementEngine.CandidatesFor` adds a **rules-made candidate** for a
damage event when the recipient permanent has protection from a colour of the damage source:
- id `ProtectionId(recipientObjectId) = -(recipientObjectId*64 + ProtectionIndex + 1)`, `ProtectionIndex = 61`
  (reserved, rejected at load like 62); kind `"protection"`; it prevents all of that event's damage, never counts down
  (615.10-style, like `PreventAll`), and is logged as a normal `ReplacementApplication` ("protection from red
  prevented 3 damage").
- It is in the 616.1 set with every other damage replacement on that event, so the recipient's controller orders it
  when there are two or more (616.1, 616.1e for prevention). **Both-orders test:** a creature with protection from red
  and a stored `damage → preventDamage` shield of 2, hit by 3 from a red source: either order prevents all 3; the
  shield is used up only in the order that applies it first (615.7). A second test with a cross-kind
  `damage → gainLife` replacement shows the observable difference.
- Source colours: the source object as it is now if it is still in the zone the damage comes from (battlefield,
  stack); otherwise its printed colours. **Declared approximation**, same class as O-41: LKI records no colours
  (adding them changes every LKI's log bytes); new open item O-42 until a colour-changing effect on a departed source
  is reachable.
- Prevented damage is not dealt: no lifelink, no deathtouch flag, no "is dealt damage" trigger (as for any prevention).
- Players with protection (702.16b–e for players) are not built: no card in the batch gives a player protection.

### 3.5 Ablations planned
Each of 3.1–3.4 gets an ablation seam on the new function (`TestProtectionAblation` flags: `IgnoreTargeting`,
`IgnoreAttach`, `IgnoreBlocking`, `IgnoreDamage`) and a test that fails with it set.

### 3.6 "Each colour that's not in your commander's color identity" (Commander's Plate)
Expanded at read time inside `EffectiveKeywords`: a `protection:outsideCommanderIdentity` grant becomes
`protection:<C>` for each of W U B R G not in the combined identity (903.4, `ColorIdentity` data) of every commander of
the **grant's source's controller** ("your", 109.5). Rulings (level 2, Wizards, Scryfall bulk 2026-11-13, oracle_id
`cae166de…`): no commander → no protection (the +3/+3 still applies; 903.4f); colourless identity → all five; two
commanders → their combined identity. Recorded as INT-21. Commander identity is fixed before the game (903.4a), so no
layer dependency arises.

## 4. Shroud, can't be blocked, landwalk, ward, a type on the host

4.1 **Shroud** (702.18a): `WhyUntargetable` step 1. 4.2 **Can't be blocked**: `cant_be_blocked` in `WhyCantBlock`
(509.1b restriction). 4.3 **Landwalk** (702.14c): `WhyCantBlock` refuses when the defending player controls a land
matching any `walk` selector of the attacker (characteristics view of each land after layer 4; I21 holds because this
runs outside layer evaluation). 4.4 **Ward grant**: `grantKeyword` `ward` + `costs` (mana only, `WardCostKinds`);
`EffectiveWard` returns the printed ward plus granted ones; several instances each apply (702.21a), as a summed cost
under D29's cost model (declared, as today). 4.5 **Host type** (Brotherhood Regalia): `changeTypes` with
`affected: equippedCreature` (HostAffected joins `changeTypes`); layer 4 reads `HostOf` (ids only, I20/I21 safe).

## 5. Static `while` conditions (one evaluator, read at application)

`WhileHolds` today knows `controls <def id>` and `controlsCommander`. New, all read fresh at each application (611.3a,
I10), with the existing `asLongAs` duration:
1. `{"condition":"host","selector":{…}}` — the static's source is attached and its host matches ("as long as equipped
   creature is legendary"). Reads the host's printed/copied supertypes (`TryEffectiveDef`), never `Derived*`: no layer
   in this engine changes supertypes, so no recursion (I21).
2. `turn` (`whose: you`) for statics (closes the static half of O-33): the source's controller is the active player.
3. `controls` with a **selector** ("a legendary Samurai", "a Mountain"): at least one permanent the source's controller
   controls matches. It reads other permanents' types (layer 4) and controllers (layer 2), so it is **allowed only on
   layer 5–7 nodes**; the loader rejects it on layer 2/4 statics by name (a dependency there would need 613.8).
4. `affected: {"self":true}` for statics (Konda's Hatamoto) — `TeamMatches` already evaluates `self` against the source.

## 6. A static ability that works from the graveyard (Anger; 113.6b, 109.5)

`StaticDef` gains `Zone` (default battlefield; `"graveyard"` in this batch). `DetectStaticEntry` runs for statics of the
zone the card just entered: a graveyard static gets its entry when the card is put into the graveyard (timestamp = that
move's Seq — Anger ruling 2004-10-04, level 2, INT-22) and is retired when it leaves (the existing retirement, keyed on
leaving the functioning zone instead of the battlefield). `EntryAppliesTo` checks "source is in its functioning zone"
instead of "source is on the battlefield". "You" is the card's owner (109.5: no controller outside battlefield/stack),
so `Ctl` is not called for a graveyard source. The affected objects are still battlefield permanents only.

## 7. Equip with a quality (702.6c, 702.6d)

`{"kind":"keyword","keyword":"equip","costs":[…],"target":{selector}}`: the selector is ANDed with "creature you
control" (702.6a). Several equip abilities are several activated abilities (702.6d, already true). Needs: supertypes
(exists), subtypes (exists), and **`commander: true`** (new selector field: the object carries a `CommanderKey`, 903.3;
read from the object, no layers). The 704.5n check ignores the quality (702.6c: restrictions don't make an equip
illegal later).

## 8. Granted abilities and trigger effects on other objects

### 8.1 Granted abilities (113.10, 113.10a, 613.1f)
New static node `grantAbility`, layer 6, `ability`: a nested v0.6 triggered or activated ability. The loader stores the
nested ability on the **source's** definition (`CardDefinition.GrantedAbilities`); the entry carries `GrantIndex`.
`EffectiveTriggers` (already the one reader for triggers) appends granted triggers after printed ones, in entry
timestamp order; `removeAllAbilities` with a later timestamp strips them as it strips keywords. A new
`EffectHooks.EffectiveActivated(obj)` does the same for activated abilities and replaces the four `def.Activated` reads
(`EngineActivated.cs` 94/208/434, `EngineManaPayment.cs` 38). An activated ability's index is printed count + granted
position; the stack item gains `AbilityDefId` (written only when it differs from the source's own def, so old logs stay
byte-identical) so resolution finds the granted ability after the grant ends (113.7a). "This creature" in a granted
ability is the object that has it; its controller activates it (602.1). New activated effect `tap` (701.26a, target
creature) for Wrench.

### 8.2 Mirror Shield's trigger
`blocks` / `becomesBlocked` (self-scoped, exist since 0.3.26) gain `partner`: a selector the other creature must match
**when the block is declared** (Mirror Shield ruling 2020-01-24, INT-23: gaining deathtouch later doesn't trigger it).
One trigger per matching partner. Effect `destroy` joins triggered effects with `subject: "triggerObject"` (the
partner, recorded on the queued trigger).

### 8.3 Grant to the trigger object or the trigger's target (Atarka, Celestial Armor, Silver Shroud)
`grantKeyword` joins triggered effects with `subject: "triggerObject" | "target"`, untilEndOfTurn, as a resolution
entry with a locked one-object set (611.2c, the spell `grantKeyword` path). Celestial Armor's ability is two effects
(attach, then grant to "that creature" = the same target): **triggered abilities get a sequence of effects** that share
the one chosen target (the general half of O-31; "if you do" stays out). Each keyword is one effect.

### 8.4 Group pump until end of turn (Nagao)
`pump` with `affected: selector` in triggers (and spells, the queued "mass pump"): a resolution entry whose
`AffectedIds` is the set matching at resolution (611.2c).

## 9. F1–F4 and G1 (owed)
F1 `PLAYER_API.md` §4 sentence → pointer to §4a (and the `dist/` copy at the version cut). F2 ward-on-target cast test.
F3 an untargeted activated ability whose cost needs the payer's {T} sources: offered and paid at 601.2g like targeted
ones (`WhyCannotActivate` stops checking the pool alone), with a test. F4 a summoning-sick land creature is not a
source while paying (302.6). G1 Forebear's Blade scenario test (host dies → trigger → attach to target creature you
control), with `ValidateState` and replay equality.

## 10. Proposed out of this batch
- **Myriad (Blade of Selves):** token copies of the attacker (707, D41/O-16), entering tapped and attacking another
  opponent (506.3, 508.4, a per-token choice), a delayed exile at end of combat, and the legend-rule choice (O-9).
  Four commit-path pieces for one card: proposed as its own walkthrough after batch 2 (tokens in triggers).
- **The Reaver Cleaver's quoted trigger:** "that many" (O-27) and Treasure creation in a trigger. The granted-trigger
  plumbing (8.1) is built now; the card stays Unimplemented until batch 5.

## 11. Tests, version, docs
- Per feature: a scenario test with `FuzzTests.ValidateState` and replay-from-log equality; ablation for each new
  rule (3.5; `WhyCantBlock` steps; `while` kinds; graveyard zone; granted trigger/activated; equip quality). 616.1:
  the two both-orders tests of 3.4. Decks: `DeckGameTests` unchanged until the compiler re-pins.
- Fuzz pool: add a protection creature, a shroud/can't-be-blocked Equipment and a granted-ability Equipment (digest
  change stated).
- Version 0.3.36, schema v0.25 (new `card-dsl.v0.25.json` + schema-diff, additive), manifest regenerated (I12),
  `COMPILER_README.md`, `dist/` folders, DECISIONS **D69** (rules-made protection candidate; parameterised keywords as
  canonical strings; granted abilities on the source's definition), INT-21..23, ARCHITECTURE (the two new legality
  functions), CHANGELOG, report, HANDOFF.

## 12. Questions for the reviewer
1. Approve the two deferrals in §10 (19 of 21 cards this batch)?
2. `cant_be_blocked` on the keyword channel (like `cant_block`), or a separate static node?
3. Protection's prevention as a rules-made candidate (§3.4) rather than a stored replacement entry, and the printed-colour
   approximation for a departed source (O-42)?
