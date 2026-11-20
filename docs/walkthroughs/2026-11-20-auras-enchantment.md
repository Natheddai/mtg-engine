# Walkthrough — slice Auras / Enchantment

> **PARKED** (ruling 669541a): reviewed and sound; resume after slice E. Only §2 (plain enchantments) was built, in engine 0.3.6.
> Asks 1–5 are answered there: no "enchant creature an opponent controls"; `hostAffected` stays on the two AE nodes (add per need);
> the §6 gate (303.4f) is confirmed for when Auras ship; v0.9 is fine for the compiler then.

Ruling edb1cc6 "Next". Base: T1 `44d730c` (plus the AE fix `0df8c32`). **No code until go-ahead.** Builds on AE (approved,
ruling edb1cc6) and on the still-valid Aura parts of the v0.6 design (`2026-11-14-v06-design.md` §6.2, §6.3, §6.6, §7.2,
§7.3 and its §12 amendments), cited as **v06 §n**. Changes from that plan are marked **new**.

## 0. Rules text (pinned CR 2026-11-06, read for this walkthrough)

| rule | what this slice relies on |
|---|---|
| 303.1, 303.2 | an enchantment is cast like a sorcery; on resolution its controller puts it onto the battlefield |
| 303.4, 303.4a, 115.1b, 601.2c | an Aura enters attached; an Aura **spell** requires a target, defined by its enchant ability and chosen on cast; the Aura permanent targets nothing |
| 303.4b, 303.4m | "enchanted" = what it is attached to; "enchanted [object]" refers to that object even on a non-Aura |
| 303.4c, **704.5m** | an Aura attached to an illegal object (as its enchant ability defines), or to nothing, goes to its owner's graveyard (SBA) |
| 303.4d | an Aura can't enchant itself; an Aura that is also a creature can't enchant anything |
| 303.4e | the Aura's controller is separate from the enchanted object's; control changes of either don't change the other |
| 303.4f, 303.4g, 303.4i | entering other than by resolving as an Aura spell, with no host specified: the player it enters under chooses a legal host as it enters; no legal host: it stays where it is (from the stack: graveyard) |
| 608.2b, 608.3b, **608.3c** | target recheck at resolution; an illegal target → doesn't resolve, to the graveyard; a resolving Aura spell enters attached to the object it targeted |
| 702.5a, 702.5c, 702.5d | enchant restricts both the spell's target and what the Aura can enchant; several instances all apply; player-enchanting Auras target and attach to players only |
| 613.7a, 613.7e | a static's effect has its object's timestamp; an Aura gets a new timestamp when it becomes attached |
| 613.1b, 613.1d, 613.8a–b | layer 2 (control), layer 4 (types); dependency: same layer, and applying the other changes this one's existence, what it applies to, or what it does |
| 614.12, 616.1 | entry replacements are checked as the permanent would exist; the affected player orders several |
| 704.3 | all applicable SBAs are performed simultaneously |

## 1. Scope

**In:**
- the `Enchantment` card type (single-type) and plain (non-Aura) enchantments (§2);
- Auras enchanting **a creature** or **a creature you control** (§3);
- Aura cast with a target (601.2c), resolution attached (608.3c), 608.3b fizzle to the graveyard;
- 704.5m inside the 704.3 batch;
- the host staged on `MoveResume` and redirect-clearing (v06 §7.3);
- "enchanted creature" statics, extended to the layer-2/4/5/6/7 static nodes after redoing the 613.8a argument (§5).

**Out, rejected by name (Unimplemented):**
- Auras enchanting a player (Curses), a land, an artifact, an enchantment or "a permanent": the enchant selector has no
  engine shape (§3.4, ask 2);
- multi-type cards (Enchantment Creature, bestow 702.103, Theros gods);
- rule-bearing enchantment subtypes: Saga (714), Class (716), Room (709), Case (719), Role (303.7, tokens), Background
  (commander, 903.12) (§2.3);
- Aura tokens; Auras entering other than by being cast (303.4f, parked as v06 D3; §6);
- protection (not an engine keyword).

The user's three decks have 17 `type:Enchantment` cards. How many are Auras, Curses or plain enchantments, I can't see from
this repo (ask 1).

## 2. Plain enchantments (what a non-Aura needs beyond the type)

1. `CardKind.Enchantment`; `CardTypeKinds["Enchantment"]`; `IsEnchantment`. The `ResolveTop` permanent arm takes it
   (303.2/608.3a). Casting needs no change (303.1, sorcery speed unless flash). The manifest's `cardTypes` and the selector
   type values gain `Enchantment` (generated). Selectors that *target* an enchantment ("destroy target enchantment") still
   have no engine shape and stay Unimplemented, exactly as artifacts did in AE.
2. Its abilities need nothing new. Static abilities create entries at ETB and triggered/activated abilities run from the
   battlefield, generically for any permanent, as artifacts showed in AE. A Glorious Anthem shape (`modifyPT` on
   `creaturesYouControl`) or an upkeep-trigger enchantment loads as soon as the type exists.
3. **Subtype gate (new).** Enchantment subtypes that carry their own rules would load as plain enchantments and silently
   lack those rules. The loader rejects them by name, Unimplemented `enchantment subtype '<X>' not implemented`: Saga,
   Class, Room, Case, Role, Background. These are table data (`V06Tables.UnimplementedSubtypes`, in the manifest), so the
   compiler's oracle sees them. Shrine and Cartouche carry no rules of their own (Cartouche is an Aura), so they are not gated.
4. **Lesson from AE's own bug (`0df8c32`):** constraint `spellBodyNotOnEnchantment` is added with the type, so the tables
   never over-promise a spell body on an enchantment.

## 3. Auras

### 3.1 Vocabulary (**new: schema v0.9**)
The v0.8 keyword ability is `{"kind","keyword","costs"}` with `additionalProperties: false`, so it **can't carry the enchant
restriction**. The v0.6 design used `{"kind":"keyword","keyword":"enchant","selector":{...}}`. This slice adds
`selector` to the keyword ability in **`card-dsl.v0.9.json`** (`schema-diff v0.8→v0.9`, I13). The selector's position is
`enchant`, a **new** position whose legal fields are the `target` position's.
- Constraint `selectorOnlyOnEnchant` (ability scope): `selector` present implies `keyword` = `enchant`; `enchant` implies
  `selector` present.
- Constraint `enchantNeedsAuraSubtype` (card scope, T1's lesson): enchant implies `Aura` in the printed subtypes. Constraint
  `auraNeedsEnchant` (card scope): `Aura` in the printed subtypes implies an enchant ability. Without one, the Aura spell would
  have no target (303.4a).
- One enchant ability per card. 702.5c (several instances) has no card in scope, so a second enchant ability is rejected by
  name.
- `enchant` keeps its empty expansion: it is a property of the card, not an ability that does anything. The loader reads its
  selector into `CardDefinition.EnchantWord`.

### 3.2 Cast (303.4a, 115.1b, 601.2c)
An Aura spell is a permanent spell with one target. `CardDefinition.TargetsRequired = 1`; `SpellTargetSelector` returns
`EnchantWord` for an Aura. `LegalTargetOptions`/`ValidateTarget` take the existing permanent-target path (as `Attach` did
in AE), so **hexproof, shroud and ward apply as for any targeted spell**. No new decision type: the existing
`TargetSelectionRequest` is used.

### 3.3 Resolve (608.2b, 608.3b, 608.3c) and the host on `MoveResume` (v06 §7.3)
- Recheck the target through the same selector (608.2b). If it's illegal, the spell doesn't resolve and goes to the
  graveyard (608.3b), by the existing `Fizzle` path for spells.
- If it's legal, `MoveZone(aura, Battlefield, ..., attachTo: target)`. `NewObject.AttachedTo = target`: the host rides on
  the move event (v06 §6.2), so there is never a window with an unattached Aura on the battlefield. The
  `ObjectMovedZoneEvent` applier sets `AttachTimestamp = Seq` when `NewObject.AttachedTo != null` (613.7e: it becomes
  attached as it enters).
- **Host staging (v06 §7.3, finding 1).** If the entry pauses for a 616.1 order (two `zoneChange` replacements matching a
  stack→battlefield move; `zoneChange` with `toZone: battlefield` is legal vocabulary today), `MoveResume` needs the host.
  It gains `bool AttachToSpellTarget`. `RebuildProposed` **re-derives** the host at resume from the stack item named by
  `CauseStack` (its first target). That item exists until `SpellResolvedEvent`, and state is frozen while the order is
  pending. This is the I18 discipline: an input read from live state, nothing snapshotted.
  **This edits a pause/resume shape:** one field, and one line in `RebuildProposed`.
- **Redirect-clearing (v06 §7.2, moved into this slice by §7.3).** In `TryApplyOne`'s `moveZone` arm, a replacement that
  sends the entering Aura elsewhere sets `NewObject.AttachedTo = null` when `dest != Battlefield`. This is the only
  `ReplacementEngine` edit. `skip` needs nothing (nothing enters). Then 608.3c doesn't happen: the Aura is wherever the
  replacement put it, unattached.
- **I20 amendment:** besides `AttachedEvent`, `AttachedTo` gets one more write path: the entering object built by
  `MoveZone`/`RebuildProposed` from the `attachTo` input. It is still read only through `HostOf`. The IL scan gains "only
  `MoveZone`, `RebuildProposed` and the applier construct a `GameObject` with a non-null `AttachedTo`". I can't express that
  in IL cleanly, so the pin is a scenario plus `ValidateState`: an Aura on the battlefield is attached or is a 704.5m
  candidate, and `AttachedTo` is only on battlefield objects (as now).

### 3.4 What an Aura can enchant (702.5a, 702.5d; ask 2)
Engine shape = an existing `target` word: `targetCreature` ("Enchant creature") and `targetCreatureYouControl` ("Enchant
creature you control"). Any other enchant selector has no engine shape and is Unimplemented by the existing rule:
- `of: player`: Curses, 702.5d. Out, because it needs a player host in `HostOf`, the "left the game" case of 303.4c, and
  player-affecting host statics;
- `types: [Land|Artifact|Enchantment]`, or no `types`.
**Ask 2:** "Enchant creature an opponent controls" would be one new target word (`targetCreatureOpponentControls`), no
other machinery. Include it, or wait for the counts.

### 3.5 704.5m in the 704.3 batch
- **Gather from S0** with the others: each battlefield Aura with `HostOf == null` (it was never attached, or its host left:
  stale id, v06 §12.10) or `!LegalAuraHost(aura, host)` → `moveRule[aura] = "704.5m"` → `SbaAction("704.5m", aura)`.
- **Performed as a move** (to the owner's graveyard) in the batch's move list, through `MoveZone`/`AppendReplaced` like
  704.5f/g/j (v06 §6.3): replaceable and pausable, using the existing `SbaBatchRemainder` shape. Nothing new there. 704.5n
  unattaches stay first (AE).
- **`LegalAuraHost(a, h)`** (303.4c/d, 702.5a): `h` is a battlefield permanent; `h != a`; `a`'s derived subtypes contain
  Aura; `a` isn't a creature; `h` matches `a`'s enchant selector **as a legality predicate, not targeting**. It is
  `Selectors.Matches` with the Aura's derived controller and `h`'s derived view, ignoring `mode`, so hexproof doesn't matter
  once attached. "Enchant creature you control" becomes illegal when the creature changes control (303.4c), which is correct.
- **The host leaves the battlefield.** Equipment stays; an Aura goes to the graveyard at the next check. Its LKI is taken at
  S0, so it is still the battlefield Aura.
- I20 is extended: `LegalAuraHost` is the only Aura legality predicate (callers: resolution, 704.5m), pinned in the IL scan
  like `LegalEquipHost`.

## 4. 704.5p
Unreachable in this slice. No effect makes an attached Aura or Equipment stop being one, or attaches a non-attachment
permanent: subtype changes affect creatures only, and no `attach` effect targets another object. Not implemented; the
`ValidateState` comment says so. Revisit with the attachment follow-ups.

## 5. "Enchanted creature" statics and the 613.8a argument redone

Same word, same selector as AE (`equippedCreature` = `{"of":"permanent","relation":"host"}`). **New:** add the alias
`enchantedCreature`. It is the v0.2 team-target word, still in the pre-0.6 vocabulary and rejected there, and it stays
v0.6-only like `equippedCreature`. Both words reduce to the same selector.

**Proposed `hostAffected` extension (ask 3):** `setController` (layer 2, Control Magic), `changeTypes` (4), `changeColors`
(5), `removeKeyword`/`removeAllAbilities` (6), `setPT`/`definePT` (7a/7b), on top of AE's `grantKeyword`/`modifyPT`. For
Equipment as well: the argument below doesn't depend on the attachment's subtype.

**613.8a, per direction.** Let H be an entry whose `affected` is `relation:host`, from attachment X:
1. **H depends on nothing (H is never ordered after B because of B).**
   - *What it applies to*: {`HostOf(X)`}, read from attachment state. No continuous effect changes attachment state; only
     `AttachedEvent`, entering attached and leaving the battlefield do. And `relation:host` has no type or controller
     filter, so no layer-2/4 effect can change H's set.
   - *Existence*: a same-layer B would have to remove X's abilities, or make X stop existing as a source. No
     `staticAffected` word matches a noncreature enchantment or artifact, and H affects only X's host. The host can't be X
     (303.4d / `HostOf != self`), and the host is a creature, never an attachment in scope. So no effect in scope reaches X.
   - *What it does*: fixed by H's own fields.
2. **Others can depend on H.** Example: B = "all creatures are Zombies" (layer 4, `eachCreature`, types-dependent) and H =
   "enchanted creature isn't a creature" (`changeTypes removeTypes Creature`, layer 4). Applying H changes what B applies to,
   so **B depends on H** (613.8a(b)) and B goes after H whatever the timestamps. The same holds in layer 2 for a
   controller-dependent B after H = Control Magic. This is the generic dependency computation `LayerPass` already does for
   every entry (`Depends2`, `A4` over the "after" states). Host entries take part because `AppliesInPass` reads `HostOf` (AE).
   **`LayerPass`, `LayerOf` and `DependencyOrder` are not edited.** Evidence: test D-H (§8) pins a host entry ordered by
   dependency rather than timestamp, and the A2 digest must stay unchanged.
3. **Expiry of this argument:** it holds while no in-scope effect can make an attachment a creature or change its
   abilities, and while `relation:host` stays unfiltered. Opalescence-style effects (make enchantments creatures), animated
   Equipment, and enchant-enchantment Auras break it.

## 6. 303.4f reachability (v06 §6.6 gate, **new instance**)
Once Auras load, one existing path can put an Aura onto the battlefield without casting it: a `zoneChange` replacement with
instead `moveZone` to `battlefield` (the Aura going to a graveyard, e.g. by 704.5m, redirected). That needs the parked 303.4f
choice. The gate: the loader rejects such a replacement by name, Unimplemented `zoneChange moved onto the battlefield could
put an Aura there without a host (303.4f)`.
- `dies` is not affected: it requires a creature, which an Aura in scope isn't.
- Cost today: no card in the 2,000-line fixture or the Perchance pool has this shape (scan run for this walkthrough). The
  implementation reports the exact verdict changes.
- `moveZone` effects that target creature cards, Clone (copies a creature) and createToken (Creature tokens only) can't
  produce an Aura, so nothing else needs the gate.

## 7. Invariants and plumbing touched

- **I18:** the host is re-derived at resume (§3.3).
- **I20:** extended to the second write path and `LegalAuraHost` (§3.3, §3.5).
- **I19:** untouched (no token or instead-emission change).
- **I16:** unchanged (the Aura's entry is one event; 704.5m moves are ordinary batch moves).
- **I21:** holds (host from the caller).
- **I12/I13:** manifest generated, new schema v0.9 + schema-diff.
- **Edited plumbing**, all named above: `MoveResume` + `RebuildProposed` (one field, one line), `TryApplyOne` `moveZone` arm
  (one line), the SBA gather (704.5m rule), `MoveZone` (`attachTo` input). Not edited: `AppendReplaced`, `ReplacementOrder`
  ordering, `LayerPass`/`LayerOf`/`DependencyOrder`, decision types.

## 8. Test plan

Every scenario calls `ValidateState` and asserts replay-from-log equality.

| # | scenario | asserts | ablation (must fail) |
|---|---|---|---|
| P1 | cast a plain enchantment (anthem shape) | enters; my creatures +1/+1 | — |
| P2 | loader: Saga/Class/Room/Case/Role/Background; Enchantment Creature; a spell body on an enchantment | rejected by name / multi-type / Constraint | delete `spellBodyNotOnEnchantment` → the grid disagrees |
| A1 | cast an Aura (+2/+2, flying) on my creature | target chosen on cast; enters attached (one move event, `AttachedTo` set, `AttachTimestamp` = its Seq); bonus | — |
| A2 | Aura targeting a hexproof opponent creature; a ward creature | not offered / ward triggers | — |
| A3 | target becomes illegal in response (killed) | 608.3b: Aura to graveyard, not attached | no recheck → enters attached to a dead id → 704.5m (a different end log) |
| A4 | host dies | next check: Aura to the graveyard (704.5m) | no 704.5m → the Aura stays on the battlefield unattached |
| A5 | "enchant creature you control": the host changes control | 704.5m: graveyard (303.4c) | — |
| A6 | Control Magic shape (`setController` host) | I control the host; the Aura's controller is unchanged (303.4e); 704.5m when the Aura leaves? (no: the effect just ends) | — |
| A7 | **both orders**: Aura spell entering under two `zoneChange` replacements matching stack→battlefield | each order ends with the Aura attached to its target; the host re-derived at resume | staged host removed → enters unattached → 704.5m |
| A8 | a replacement redirects the entering Aura to exile | in exile, `AttachedTo` null, `ValidateState` holds | no clearing → `ValidateState` fails |
| A9 | 704.5m and a dying creature with two replacements in one check, both orders | one marker; 704.5n (none), then moves (Aura and creature); resume runs the remainder | — |
| D-H | layer 4: host "isn't a creature" + "all creatures are Zombies" with the Zombie effect's timestamp earlier | the Zombie effect ordered after (dependency), not by timestamp; A2 digest unchanged | timestamp-only order → the host becomes a Zombie |
| L1 | loader: enchant player/land/artifact/permanent, two enchants, enchant without Aura, Aura without enchant, `selector` on equip, the v0.5 `enchantedCreature`, zoneChange→battlefield gate | rejected by name / Constraint | delete `enchantNeedsAuraSubtype` → a non-Aura with enchant loads |
| I20 | IL scan + decoys: `LegalAuraHost` called elsewhere; an `AttachedEvent` built elsewhere | reported | — |
| F | fuzz pool: one Aura (+N/+N), one Control-Magic Aura, one anthem | `FUZZ-REACH` gains `auraEntered=`, `sba704_5m=`; 1000 games | — |

## 9. Asks
1. **Counts:** of the 17 `type:Enchantment` cards, how many are Auras by enchant kind (creature / creature you control /
   creature an opponent controls / player / land / permanent), how many are plain, and how many carry a gated subtype (§2.3)?
   Ask 2 and the gate list depend on it.
2. Include "enchant creature an opponent controls" (one target word), or not yet?
3. Extend `hostAffected` to layers 2/4/5/6/7a/7b as argued in §5 (for Equipment too), or keep AE's two nodes and add per need?
4. Confirm the §6 gate (reject `zoneChange` → battlefield replacements) over building the parked 303.4f decision now.
5. Schema v0.9: the compiler must emit v0.9 for Auras. Is that acceptable to the compiler's plan?

## 10. After this slice (one line each)
- **C (replacement scope/instead + enters-tapped family):** no dependency on Auras. The §6 gate is lifted once C's scope
  work plus the 303.4f decision exist.
- **E (trigger scope):** "whenever enchanted/equipped creature attacks/dies" needs `relation` at `triggerSource` and
  `LastKnownInfo.Attachments` (AE ask 5). It depends on this slice only for the word `enchantedCreature`.
- **Attachment follow-ups:** living weapon, reconfigure, attach/unattach effects, equip restrictions, 704.5p. They reuse
  `LegalAuraHost`/`LegalEquipHost`.
- **Multi-type cards:** Enchantment Creature, bestow, Ancient Den. They redo §5.3's expiry argument.
