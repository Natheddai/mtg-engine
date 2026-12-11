# Walkthrough — Card batch 2: trigger events, tokens, counters (+ the batch 1 checker fixes)

Status: **design only, no code.** For review before the build. Engine 0.3.36 / schema v0.25 → proposed 0.3.37 / v0.26,
`PlayerApi` 1.1.1. Mandate: mtg-reviewer `REVIEWER_STATUS.md` Next item 1 (`main` `c55a103`), `notes/card-push-plan.md`
batch 2, must-fix A1/A2/B1/C1 of `rulings/compiler/COMPILER-2026-12-11-batch1-r5.md` as widened in
`COMPILER-2026-12-11-f47045f-review.md`, and H1–H4 of `rulings/engine/ENGINE-2026-12-11-522e9a2-review.md`. **No batch 2
ruling file exists in `rulings/engine/` yet**, so (as in batch 1) this walkthrough is the PR's first commit and the batch
stops here for its one walkthrough review (REVIEWER_START §3).

**In plain terms:** the plan names 23 deck cards for this batch, mostly Dáin's. I wrote each one as card data and ran the
engine's own card checker on it, so the list below is what the engine actually refuses today, not a guess. Three of the
23 already work (Gold Pan, Goldvein Pick, Thorin, Company's Leader: they only need the compiler to write them). Nineteen
need about ten general pieces: triggers on casting a spell, on becoming tapped, on becoming the target; "attacks alone";
counters put by triggers (including the new hone counter, CR 122.1j); "that player" and "that much"; targets for any
triggered effect; "if you control …" checks on triggers; "creature or Vehicle" style either-or filters. **One card is
proposed to wait:** Thorin, Mountain-king (it needs "any number of targets", a reflexive trigger and "damage equal to its
power": batch 5). The batch also fixes the checker's own smoke games that held back 8 batch 1 deck cards and ~58 other
cards. Nothing here needs a Magic decision from the user; §9 lists the questions for the reviewer.

## 1. Probe: what the 0.3.36 checker says today

Method: one hand-written card file per batch card (the shape the compiler would emit, following the manifest), run through
`check-card` at `f8029c7`. Files are scratch, not committed; the build commits them as test cards (§8).

| Card | 0.3.36 verdict (cause: reason) | Needs (§) |
|---|---|---|
| Gold Pan, Goldvein Pick | **pass** (Treasure via `predefined`, host combat-damage watcher) | compiler only |
| Thorin, Company's Leader | **pass** (two Treasures; watcher not driven by the smoke) | compiler only; smoke (§7.3) |
| Cathars' Crusade | Unimplemented: `addCounters` in a triggered | §4 (group) |
| Electrostatic Infantry | Vocabulary: `on` `castSpell` | §2.1, §4 (self) |
| Erebor Flamesmith, Sram | Vocabulary: `on` `castSpell` | §2.1 (+ `anySubtypes` for Sram) |
| Gimli of the Glittering Caves | Unimplemented: `addCounters` in a triggered | §4 (self); Treasure part passes |
| Indebted Samurai | Unimplemented: `addCounters` in a triggered (optional) | §4 (self, `optional` exists) |
| Dwalin, Weaponmaster | Vocabulary: counter kind `hone` | §4.2 hone (122.1j), §4 (group) |
| Seven-Tail Mentor | Unimplemented: `target` selector in a triggered `addCounters` | §5 targets, §3.3 `anyOf` |
| Tarrian's Soulcleaver | Position: `anyTypes` at `triggerSource`; then `relation: host` as a trigger effect target | §3.1, §4 (host) |
| Colossal Majesty, Dragonmaster Outcast | Unimplemented: interveningIf `controls` (definition selector, atLeast 1 only) | §6 |
| Garruk's Uprising | Position: `stats` at `triggerSource`; interveningIf as above | §3.1, §6 |
| Eiganjo Exemplar | Position: `anySubtypes` at `triggerSource`; no `alone` | §3.1, §2.4, §4.3 pump triggerObject |
| Reyav, Master Smith | no "enchanted or equipped" field | §3.2 `attachedBy` |
| Warchanter Skald | Vocabulary: `on` `becomesTapped` | §2.2, §3.2, §6 (`is` condition) |
| Dwarven Mine | Constraint: `selfExcludes_state` ("enters untapped") | §2.5 |
| Gimli, Counter of Kills | Vocabulary: `ref` `triggerPlayer` | §5.2 |
| Thunderbreak Regent | Structure: no `by` on a trigger | §2.3, §5.2 |
| Wrathful Red Dragon | Structure: no damage `source`; no "that much" | §5 (any target), §5.3 |
| Thorin, Mountain-king | not probed | **proposed: wait for batch 5** (§10) |

So: 22 cards in, 3 of them compiler-only. Plus the 8 batch 1 deck cards freed by §7 (Brotherhood Regalia, Commander's
Plate, Dúnedain Blade, Konda's Hatamoto, Anger, Celestial Armor, Silver Shroud Costume, Nagao) = **up to 30 deck cards**
once the compiler half lands.

## 2. New trigger events (schema v0.26: `trigger.on` values, each with `valuesSince` 0.26)

No new log event type is needed: every new trigger is detected from events already logged (I3, I8 unchanged).

### 2.1 `castSpell` (601.2i, 707.10)
Triggers when a spell **becomes cast** (`SpellCastEvent`), after 601.2a–h, so it goes on the stack above the spell and
resolves first (Wizards rulings on Electrostatic Infantry, Erebor Flamesmith, Sram, Thunderbreak: "resolves before the
spell"; Sram: "even if that spell is countered"). A copy is not cast (707.10): `SpellCopiedEvent` never triggers it.
- Shape: `{"on":"castSpell","source":{"of":"spell","controller":"you","anyTypes":["Instant","Sorcery"]}}`. `source` is a
  selector over the spell (`of: spell`) read from the stack object's characteristics as cast (601.2i applies modifiers
  first). Fields allowed: `controller`, `types`, `anyTypes`, `subtypes`, `anySubtypes`, `notTypes`, `supertypes`,
  `colors`. New position name `castSource` so the manifest lists exactly these.
- Detection: one watcher pass after `SpellCastEvent` over the battlefield (the commander in the command zone has no
  battlefield abilities; 113.6). Group semantics: one trigger per matching spell (603.2c).
- `triggerObject` = the spell (stack object id); `triggerPlayer` = its caster (§5.2).

### 2.2 `becomesTapped` (603.2e, 701.26a)
`ObjectTappedEvent(Tapped: true)` for a permanent already on the battlefield. Never on entering tapped (603.2e) and never on
a tap of an already-tapped permanent (no event is logged then; Warchanter Skald ruling 1). Every tap counts: attack (508.1f),
costs, effects. Self and watcher forms (`source` as today); `orOn` accepts it.

### 2.3 `becomesTarget` (603.2e; 702.21a uses the same event)
"Whenever [selector] becomes the target of a spell or ability [an opponent controls]". Fires when the spell becomes cast
(601.2i), when an activated ability is activated (602.2b), and when a triggered ability's target is chosen at placement
(603.3d), once per targeted object per spell/ability (603.2c: two Dragons targeted → two triggers; one Dragon targeted twice
by one spell → once). New optional trigger field `by`: a selector `{controller: opponent|you|any}` over the spell or
ability's controller. `triggerObject` = the targeted permanent; `triggerPlayer` = the controller of the spell or ability.
Ward stays its own cost path (D29); this is the general event beside it, not a rewrite of ward.

### 2.4 `attacks` with `alone: true` (506.5, 702.83b)
"Attacks alone": the only creature declared as an attacker in that declare-attackers step. A new bool trigger field
`alone`, legal only with `on: attacks` (constraint `aloneNeedsAttacks`). Evaluated on the declaration event, so a
creature put onto the battlefield attacking later doesn't change it.

### 2.5 "enters untapped" (Dwarven Mine; 603.6a, 603.10)
Today `selfExcludes_state` refuses `state` on a `self` source. Proposal: allow `state: ["tapped"|"untapped"]` on the trigger
source of `entersBattlefield` only, read on the entered permanent right after the event (603.6a "looks forward"), so an
entry replacement that taps it (the Mine's own "unless") is already applied. The constraint stays for every other event.

## 3. Trigger source filters

### 3.1 `stats`, `anyTypes`, `anySubtypes` at `triggerSource` (and `castSource`)
Same evaluator the target path uses (`stats` reads derived power/toughness/mana value, I21). Enters watchers read the
entered object after the event, so a static or a counter-entry replacement counts (Garruk's Uprising ruling 3); leave/dies
watchers read LKI (603.10a), which already carries types; `stats` there reads LKI power/toughness (added to the LKI record
only if absent; check in the build, I22 IL scan stays green).
**Tarrian's Soulcleaver** "another artifact or creature is put into a graveyard from the battlefield" is `on: dies` with
`anyTypes: [Artifact, Creature]` and `other`: CR 700.4 defines "dies" as "is put into a graveyard from the battlefield" for
any object, and `DetectLeaveWatchers` already sees every mover. A test pins a noncreature artifact (a Treasure sacrificed)
triggering it.

### 3.2 `attachedBy` (Reyav, Warchanter Skald: "enchanted or equipped")
New selector field: `attachedBy: <selector>` = "has at least one permanent attached that matches", e.g.
`{"anySubtypes":["Aura","Equipment"]}`. Positions: `triggerSource`, `target`, `conditionObject`, `staticAffected`,
`effectCount`. Reads `Attachments` of the candidate (live for enters/attacks/tapped; LKI `Attachments` for leaves).
Reyav ruling 1 (enchanted *and* equipped triggers once) falls out: it is one selector match per creature.

### 3.3 `anyOf` (Seven-Tail Mentor "creature or Vehicle"; later "historic")
New selector field: `anyOf: [<selector>, …]`, each a restricted selector (only characteristic fields: types, subtypes,
supertypes, colors, their `not`/`any` forms), matching when any one does. Legal wherever `types` is. This also removes the
manifest's `costModifier.notExpressible` "historic" note (700.6: an any-of across a type, a supertype and a subtype); I don't
change cost modifiers in this batch, only the note.

## 4. Counters from triggered abilities

`addCounters` becomes implemented in triggered abilities (it is already in spells and activated abilities). Target forms:
`self`; a group `mode: each` (locked at resolution, 608.2h, the same code as 0.3.36's group pump); `relation: host` ("equipped
creature", read at resolution; unattached → does nothing); `ref: triggerObject`; and a chosen target (§5). Cathars' Crusade
ruling: the creature that entered also gets one (it's on the battlefield at resolution), pinned by a test.

### 4.1 `optional` on a triggered `addCounters` (Indebted Samurai)
Existing flag (D61), one `OptionalEffectRequest`; nothing new.

### 4.2 Hone counters (122.1j; layer 7c, 613.4c)
Counter kind `hone` (`valuesSince` 0.26). Rule: "A hone counter on an Equipment gives +1/+0 to any creature that
Equipment is attached to." Implementation: in layer 7c, beside +1/+1 counters, a creature's power adds the hone counters on
every Equipment attached to it. Read from the counters, not from an ability, so "lose all abilities" on the Equipment doesn't
stop it (Dwalin rulings 2–3). Unattach, leaving, or removing counters changes power immediately (ruling 1): it is derived,
never cached (I10). This touches the layer module (I11), so it is designed here: no new entry kind, a read inside the
existing 7c sum; no dependency (613.8) change since 7c sums commute. Ablation: drop the hone read → the Dwalin scenario
test fails.

### 4.3 Triggered `pump` on `triggerObject` (Eiganjo Exemplar)
Trigger shape `pump.triggerObject` (`triggerShapesSince` 0.26), same lock as 0.3.36's `grantKeyword.triggerObject`.

## 5. Targets for any triggered effect, and the trigger's players and amounts (O-30)

### 5.1 One target path
Today a triggered ability's chosen target exists for `attach` and `grantKeyword`, `controller: you` permanents only, through
`TriggerTargetMatches` (O-30's second legality path). Proposal: **any** triggered effect whose `target` (or `attachment`)
selector has `mode: target` gets a chosen target at placement (603.3d, D60's paused `AbilityTargetsRequest`), for permanents
of any controller and for players (`of: any` = "any target", 115.4). Legality is one function for every path: a
`LegalTarget(selector, candidate, controller, sourceColors)` that calls `WhyUntargetable` then `Selectors.Matches` on the
characteristics view, used by spells, activated and triggered abilities. `TriggerTargetMatches` is deleted. 608.2b recheck
on resolution through the same function.
**Ward on a triggered ability's target** (newly reachable: the target can now be an opponent's permanent). Ward is a cost
(D29), paid by the targeting player when the spell or ability is put on the stack. For a trigger, the controller is asked
at placement exactly as for an activated ability (the option shows the ward cost; an unaffordable target isn't offered,
1.1.0 rule). Question Q2.

### 5.2 `triggerPlayer` (Gimli, Counter of Kills; Thunderbreak Regent)
New `ref` value for a player selector: the player the trigger event names, per event: `dies`/`leavesBattlefield` → the
mover's controller as it last existed (603.10a, the LKI controller already derived, I23); `castSpell` → the caster;
`becomesTarget` → the controller of the spell or ability; `dealsDamage`/`isDealtDamage` → the damaged player, if a player;
any other event → refused at load (Position). Recorded on the queued trigger (`QueuedTrigger.EventPlayer`), so it's in state
(I7). Gimli ruling: if Gimli dies with opposing creatures, it triggers for each (leave watchers look back; a test).

### 5.3 "that much" and "it deals" (Wrathful Red Dragon)
- Amount kind `eventAmount` (positions: trigger effect only, on `dealsDamage`/`isDealtDamage`): the damage dealt by the
  triggering event, after prevention and replacement (603.2g, 120.3). Recorded on the queued trigger (`EventAmount`). This is
  the one piece of O-27 this batch takes; O-27 stays open for X, "this way", `statOf triggerObject`.
- A `damage` effect's new optional `source` slot: `{"of":"permanent","ref":"triggerObject"}` = the damaged Dragon deals
  it. If that Dragon left the battlefield (lethal damage), it still deals the damage using its last known information
  (608.2h, 113.7a), through `DealAbilityDamage`'s gone-source path (O-41 noted, unchanged).
- Target "any target that isn't a Dragon": `{"of":"any","mode":"target","notSubtypes":["Dragon"]}` (a player has no
  subtypes, so a player always matches), through §5.1.

## 6. Conditions on triggers (603.4) and the `is` condition

- `interveningIf` with `controls` takes any `conditionObject` selector and `atLeast` (today: definition selector, atLeast 1).
  Same evaluator as the static `while` (0.3.36, `staticGate`), so `controls` has one reader. Checked when it triggers and
  again on resolution (603.4; Colossal Majesty and Garruk's Uprising rulings). O-22 (the extra check at placement) is
  unchanged and noted.
- New condition kind `is`: `{"condition":"is","selector":{…}}` = "this object matches" (Warchanter Skald: "if it's enchanted or
  equipped" = `is` + `attachedBy`). Positions: `interveningIf`, `activateIf`, `while`. The existing `selfState` stays
  unimplemented (it's the special case of `is` + `state`; recorded as a candidate to retire).

## 7. Batch 1 must-fix (checker smoke, manifest, oracle) and H1–H4

### 7.1 Checker smoke (`CheckCard.cs`) — A1, A2 widened
- **A1** Equip with a quality (702.6c): the smoke picks the equip ability and a host that meets it, whatever the order on the
  card (a legendary helper for "Equip legendary creature", a commander for "Equip commander", a Human for "Equip Human").
  Activated "tap target creature" (and other targeted activations) on lands and artifacts: the smoke supplies an opposing
  creature as a target and the mana to pay. Pinned with Brotherhood Regalia, Commander's Plate, Dúnedain Blade, Wrench and a
  Trip Noose-shaped test card.
- **A2** Self statics: `AssertStaticsLive` asserts on the **source itself** for `affected: self`, on the buddy only for the
  others; the expected count of continuous effects counts only statics that are live (Konda's Hatamoto: bushido is a
  trigger, not a static, so it never adds an entry). Gated statics (`asLongAs` with a `while`): the smoke first makes the gate
  true (controls a matching permanent / host matches / it's the right turn) and asserts live, then closes it and asserts
  not live (Spider-Girl's `no live entry for static grantKeyword/asLongAs`). Pinned with Konda and the 45-card class (one
  test card per shape).
- **B1** Nagao's smoke (`DrawUntilHas(grizzly)`): the group-pump trigger smoke sets up its Samurai directly instead of
  drawing one.

### 7.2 Manifest (B1) and oracle (C1)
- Static `zone` (Anger) listed in the static node's fields with `since` 0.25 in `v06.staticNodes`; attach-then-grant
  (Celestial Armor, Silver Shroud Costume) and the group pump (Nagao) in `triggerShapes`/`triggerShapesSince` 0.25 (they
  shipped in 0.3.36, so the `since` is 0.25: the compiler may emit them at its current stamp once it re-pins).
- `contract/oracle/ManifestOracle.cs.txt` (+ the test copy): a case for field type `ability` (`grantAbility`), with a test
  that the oracle and the loader agree on a `grantAbility` card.

### 7.3 The CI gate (R-5 per shape)
New test `BatchShapeCheckCardTests`: runs `check-card` on every file in `src/MtgEngine.Tests/data/shapes/` and fails on
anything but `pass`. One card per shape this batch and batch 1 added (≈ 30 files, hand-written in the compiler's emitted
form, each with a `shape` comment field in its file name). It runs in gate 1, so CI fails if the smoke breaks a shape.
The smoke also drives watcher triggers when no probe creature matches (Thorin, Company's Leader today says "not driven"):
it creates a matching creature from the source selector (a token with those types/subtypes) and attacks with it.

### 7.4 H1–H4
- **H1** `PlayerApi` 1.1.1 (patch: no member changes; CHANGELOG line "F3 shipped in 0.3.36"). §5.1's widening uses the
  existing `AbilityTargetsRequest` (players already appear as `TargetType.Player` options for spells), so still a patch.
  If the review reads it as a visible new behaviour, 1.2.0 is taken by the combat preview (D67): Q3.
- **H2** report wording only (seed 715 cause), noted in this batch's report.
- **H3** Plain keyword names: DECISIONS D70 records the policy: **every new keyword value gets a `valuesSince`** (gated like
  `landwalk`), and `shroud`/`cant_be_blocked` get `valuesSince` 0.25 retroactively (a v0.24 file naming them is refused,
  Vocabulary). This is a behaviour change for v0.24 files; no compiled card uses them at 0.24 (compiler stamps 0.25).
- **H4** O-43: the `host` condition reads printed types/supertypes; also `attachedBy` (§3.2) will read derived ones, so the
  build moves `host` to the derived view too and closes O-43 in the same slice if the change is local (one reader).

## 8. Schema, manifest, tests

- **Schema v0.26** (additive minor, I13): `on` values `castSpell`, `becomesTapped`, `becomesTarget`; trigger fields `alone`,
  `by`; selector fields `attachedBy`, `anyOf`; positions `castSource`; `ref` `triggerPlayer`; amount kind `eventAmount`;
  damage slot `source`; counter kind `hone`; condition `is`; `anyTypes`/`anySubtypes`/`stats` at `triggerSource`;
  `state` on an entering self source. `schema-diff v025→v026` exit 0; every new value has its `since`.
- **Version gates:** a v0.25 file using any of the above is refused by name (scratch loop as the batch 1 review did, then
  kept as `Test_B2_VersionGates`).
- **Tests** (`B2TriggerEventTests`, `B2CounterTests`, `B2TargetTests`, `B2ConditionTests`, `BatchShapeCheckCardTests`):
  each scenario calls `FuzzTests.ValidateState` and asserts replay-from-log equality. Named cases: cast trigger resolves first
  and survives a counter; copy doesn't trigger; tapped trigger not on entering tapped, not on a no-op tap; becomes-target
  once per object per spell, `by` opponent only, triggerPlayer = that controller; attacks alone vs two attackers; Mine enters
  tapped → no Dwarf; Cathars includes the newcomer; hone +1/+0 survives lose-all-abilities and ends on unattach; Soulcleaver
  on a sacrificed Treasure; Gimli dying with two opposing creatures → two triggers; Wrathful Red Dragon dealt lethal damage
  still deals that much; ward on a trigger target; intervening-if false at resolution → nothing. 616.1 is not touched.
- **Ablations** (one-line failures in the report): no `castSpell` copy exclusion; tapped trigger on entering tapped; hone read
  removed; intervening-if not rechecked at resolution; `WhyUntargetable` skipped for trigger targets.
- **Fuzz:** add the new shapes to the pool on a fresh `seed % 8` slot; any digest change in other games is explained.
- **Contract:** capabilities, `COMPILER_README.md` (new shapes with one example each), schema v0.26 + schema-diff; dist 0.3.37.

## 9. Questions for the reviewer
1. **Thorin, Mountain-king** waits for batch 5 (§10)? 22 of 23 in this batch.
2. **Ward on a triggered ability's target** (§5.1): paid at placement by the trigger's controller, like an activation (D29's
   timing), unaffordable targets not offered. OK as the general rule, or keep trigger targets `controller: you` this batch
   and leave Wrathful Red Dragon for later?
3. **PlayerApi** 1.1.1 for the whole batch (H1), given §5.1 uses existing requests?
4. **H3 policy**: retro-gate `shroud`/`cant_be_blocked` at 0.25 (refuses v0.24 files naming them), or record "plain keyword
   names are ungated" instead?
5. **`becomesTarget` timing**: at 601.2i / 602.2b / 603.3d as above (Wizards rulings on Thunderbreak say its trigger resolves
   first). The INT entry would cite those rulings (level 2); is that enough, or is a CR line wanted?

## 10. Deferred
**Thorin, Mountain-king**: "attach any number of target Equipment you control to target creature you control" (a variable
number of targets, 601.2c/115.1d), then "When one or more Equipment become attached to that creature this way" (a reflexive
trigger, 603.12) dealing "damage equal to its power" (`statOf`, O-27). All three are batch 5 pieces (amounts and "if you do");
it goes there.

## 11. IDs reserved
D70 (keyword `valuesSince` policy + this batch's trigger-target unification), INT-24 (cast/target triggers resolve first:
Thunderbreak, Sram, Electrostatic Infantry rulings), INT-25 (hone counters, 122.1j + Dwalin rulings), INT-26 (Gimli: one
trigger per opposing creature dying with it), O-43 (H4, may close in the build). O-30 closes with §5.1.
