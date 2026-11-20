# Walkthrough — slice AE: Artifacts + Equipment

Ruling 8f3814e §2 (go: ruling 4323f8e ask 4). Base `c4a193b`. **No code until go-ahead.** AE absorbs the attachment plan of the
v0.6 design (`2026-11-14-v06-design.md` §6–§7, with its §12 amendments). That plan's "D1/D2" never shipped (the name D1 was
reused for the copy/SBA/layer slice). What is still valid is taken as is and cited as **v06 §n**; changes are marked **new**.

## 0. Rules text (pinned CR 2026-11-06, `docs/cr/MagicCompRules_20261106.txt`, read for this walkthrough)

| rule | what AE relies on |
|---|---|
| 301.1 | an artifact is cast like a sorcery (main phase, empty stack) and uses the stack |
| 301.5, 301.5a | Equipment is an artifact subtype; it can be attached only to a creature; that creature is "the equipped creature" |
| 301.5b | Equipment enters **unattached**; equip attaches it to a creature you control; control of the creature matters only at activation and resolution |
| 301.5c | an Equipment that is also a creature can't equip (unless reconfigure); one that loses the subtype can't equip; can't equip itself; equipping an illegal or nonexistent permanent → unattached by SBA, stays on the battlefield; one creature at most |
| 301.5d | Equipment's controller is separate from the creature's; control changes of either don't change the other; only the Equipment's controller activates its abilities |
| 701.3a–d | attach = move it onto the object; can't attach to what it couldn't equip; **illegal attach doesn't move; attach to the current host does nothing**; unattach; leaving (either side) counts as becoming unattached |
| 702.6a, c, d | "Equip [cost]" = "[Cost]: Attach this permanent to target creature you control. Activate only as a sorcery."; restrictions narrow the target only; several equip abilities may each be activated |
| 602.5d | "activate only as a sorcery" = sorcery timing |
| 608.2b | targets rechecked at resolution; all illegal → the ability doesn't resolve |
| 613.7a, **613.7e** | a static's effect has its object's timestamp; an Equipment **receives a new timestamp each time it becomes attached** |
| 613.1f, 613.4c | keyword grants: layer 6; +N/+N: layer 7c |
| 613.8a–c | dependency: same layer, and applying one changes the other's existence, what it applies to, or what it does |
| 611.3a | a static's effect applies at every moment to whatever its text indicates (not locked in) |
| 704.3 | all applicable SBAs are performed simultaneously as one event |
| 704.5n | an Equipment attached to an illegal permanent or to a player becomes unattached; it stays on the battlefield |
| 701.21a | sacrifice: the controller moves it from the battlefield to its owner's graveyard |
| 508.1m, 508.3a, 603.3a | attack triggers trigger on declaration; a triggered ability's controller is its source's controller |

## 1. Scope

**In AE:** the `Artifact` card type (single-type cards); the `Equipment` subtype; attachment state and one event; `equip` (the v0.6
keyword expansion) as a generic activated ability; SBA 704.5n; "equipped creature" statics for `grantKeyword` (layer 6) and
`modifyPT` (layer 7c); 613.7e timestamps; `sacrifice ~` on artifacts (already implemented, unblocked by the type).

**Not in AE, rejected by name (cause Unimplemented) as today:** artifact creatures and every other multi-type card (§9 ask 1);
Auras and Enchantment (next slice); Treasure tokens; enters-tapped (C); "whenever equipped creature attacks" (§7; needs E);
`relation: host` with any other static node (`changeTypes`, `setController`, `changeColors`, `setPT`, `definePT`,
`removeKeyword`, `removeAllAbilities`); `attach`/`unattach` effects other than the equip expansion; living weapon, reconfigure,
equip restrictions (702.6c). Pre-0.6 input gains only the `Artifact` type: equip and host statics exist only in v0.6+ (§2.4).

Ranking (ruling 8f3814e, compiler `5f45a77`): `type:Artifact` 64, `keyword:equip` 46, `cost:sacrifice ~` 10, "equipped creature
gets +N/+N" 10, "whenever equipped creature attacks" 5. What AE actually unlocks depends on how many of the 64 are artifact
creatures, which I can't see from this repo (§9 ask 1).

## 2. Vocabulary and loader

1. **Card type.** `CardKind.Artifact`; `CardTypeKinds["Artifact"]`. The manifest's `cardTypes`, and the selector `types`/`notTypes`
   values, gain `Artifact` (generated, I12). The schema's `types` is a free string array, so there is no schema change. I expect
   `schema-diff` to report `versionOk: true`; if it doesn't, cut v0.9 (I13).
2. **Permanent spell.** `CardDefinition.IsArtifact`; `ResolveTop`'s `CardEffect.None when def.IsCreature || def.IsLand` arm also
   takes `IsArtifact` (608.3: a permanent spell enters). Casting needs no change (`CanCastNow` = sorcery speed unless flash, 301.1).
   `{T}` costs on a noncreature artifact ignore summoning sickness: `WhyCannotActivate` already checks it only for creatures (302.6).
3. **Equip.** `abilityKinds.keyword.keyword` implemented = `["equip"]` (enchant, livingWeapon, reconfigure stay Unimplemented).
   The expansion already exists (v06 §3.6). `V06Checker.Reduce` gains a `keyword` case that replaces the ability with its
   expansion, then reduces that like any activated ability. New effect node in the loader: `CardEffect.Attach` (activated only),
   with `attachment: {self: true}` and `to` = new `target` word **`targetCreatureYouControl`** =
   `{"mode":"target","of":"permanent","types":["Creature"],"controller":"you"}`. `ActivatedTargets["attach"] =
   ["targetCreatureYouControl"]`, so the manifest gains it from the table.
4. **Host statics.** New `staticAffected` word **`equippedCreature`** = `{"relation":"host"}`, accepted only for
   `grantKeyword` and `modifyPT`. The word is a v0.6-only row: lowering (`Sel`) and the pre-0.6 `StaticTargets` must not accept
   it, so a v0.5 static `"target":"equippedCreature"` stays rejected both ways and the lowering cross-check stays equal. (How: the
   shorthand row is marked v0.6-only and `Sel` skips such rows. That's a code detail; the test is the cross-check plus one reject row.)
   The `staticAffected` set is creature-only today, and that matters for §4.3.
5. **Sacrifice ~.** `costs.sacrifice` with `selector:{self:true}` is implemented since B1 (701.21a, LKI resolution 113.7a/608.2h).
   On an artifact it needs nothing new and no new decision type. Hedron Archive's shape (`{2}`, `{T}`, sacrifice self: draw two)
   becomes a test card.

## 3. Attachment state and the event (v06 §6.1–6.2, §12.10–11)

```csharp
public sealed record GameObject(..., Target? AttachedTo = null, int AttachTimestamp = 0);           // both JSON-omitted at default
public sealed record AttachedEvent(int Seq, int AttachmentId, Target? OldHost, Target? NewHost, string Reason, int? CauseStackId) : GameEvent(Seq);
```
- `AttachedTo` lives on the attachment (301.5c: one host at most). `Target` and not `int`, so Auras that enchant players reuse it.
- **400.7:** a zone change builds a new object with `AttachedTo = null`. Ids are never reused, so a stale id can't alias anything.
- **`HostOf(obj, state)`** is the only reader: the host if `AttachedTo` names a permanent that is on the battlefield, else null.
  "Attached" ≡ `HostOf != null` everywhere: selector `state`, `selfState`, layers, SBA (v06 §12.10).
- **Host leaves:** the attachment becomes unattached by 701.3d at that moment (`HostOf` is null). No event is logged and the stale
  `AttachedTo` stays (v06 §12.10, unchanged). The host's own LKI is taken before its move (`LkiOf`; S0 inside an SBA batch,
  INT-3), so it includes the Equipment's +N/+N and keywords (603.10a, 608.2h).
- **Applier** (pure, no ids): `AttachedTo = NewHost`; when `NewHost != null`, `AttachTimestamp = ev.Seq` (613.7e/701.3c). An
  unattach keeps the timestamp; nothing reads it while unattached. `OldHost` is the live host (`HostOf`), audit only.
- **Reasons** (closed list): `equip`, `sba 704.5n`. Others arrive with Auras and the attachment follow-ups.
- **Commit path:** a direct `Append`, not routed, and not a hooked kind (v06 §7.1, unchanged). No DSL replacement can match
  "would attach", `AppendReplaced`/`ReplacementEngine` are not edited, there is no instead-chain, and I19 is untouched.
- **No LKI field now.** v06 §6.1 planned `LastKnownInfo.Attachments` for "equipped creature dies"; AE has no reader for it. It is
  deferred to the trigger slice (E), so AE changes no event shape except the new one (§9 ask 5).
- **`ValidateState`:** a non-null `AttachedTo` only on battlefield objects; its id is below `NextObjectId`;
  `AttachTimestamp` ≤ the last `Seq`; `HostOf(x) != x`.

**I20 (new invariant, v06 §7.5):** `AttachedEvent` is appended only by `AttachObject`/`UnattachObject`; `AttachedTo` is read only
by `HostOf`, the applier, serialization, `ValidateState` and the LKI builder; attach legality is decided only by
`LegalEquipHost` (equip resolution and 704.5n). Pinned like I19: an IL scan plus an ablation (a decoy method that appends the
event directly makes the test fail).

## 4. Equip: activation and resolution (v06 §6.5)

1. **Activation** is the B1 path with no change: `WhyCannotActivate` (only the Equipment's controller can activate, 301.5d/602.2;
   sorcery timing, 602.5d), targets from `LegalTargetOptions` through the `targetCreatureYouControl` selector evaluated on the
   derived controller (I21 view), and costs paid together. 702.6d: several equip abilities are separate activated abilities.
2. **Resolution** (`CardEffect.Attach`), in this order:
   - Target: the 608.2b recheck through the same selector with the ability's controller. If it's illegal (left the battlefield,
     not a creature, control changed: 301.5b), the ability doesn't resolve (`SpellResolvedEvent` Fizzle, as for other abilities).
   - Source: if the Equipment isn't on the battlefield (the same object id), nothing happens. The ability still resolves, it
     just has nothing to attach (v06 §6.5, A44).
   - `HostOf(equipment) == target`: nothing, no event, no new timestamp (701.3b).
   - `!LegalEquipHost(equipment, target)`: it doesn't move (701.3b).
   - Else `AttachObject(equipment, target, "equip", stackId)`.
3. **`LegalEquipHost(e, h)`** (301.5, 301.5c): `h` is a battlefield permanent; `h != e`; `h`'s derived types contain Creature;
   `e`'s derived subtypes contain Equipment; `e`'s derived types don't contain Creature (reconfigure is out of AE). Derived reads
   are fine here: this runs outside layer evaluation (I21 is about selectors inside layers).

No new decision type, no pause shape, no 616.1 interaction.

## 5. SBA 704.5n inside the 704.3 batch

- **Gather from S0** with the other rules: each battlefield object with `HostOf != null` and `!LegalEquipHost(o, host)` →
  `SbaAction("704.5n", o.Id, null)`. Reachable in AE when the host stops being a creature (a layer-4 `changeTypes` static that
  removes Creature). The rest of 301.5c can't happen in AE: no supported effect makes a noncreature artifact a creature or removes
  its subtype, because every `staticAffected` word is creature-typed. "Attached to a player" can't happen for Equipment.
- **Performed first in the batch**, right after the `StateBasedActionsEvent` marker and before the moves: the marker lists
  unattaches, then moves, then losses. This is equivalent to "simultaneously" (704.3) for two reasons. The unattach isn't
  replaceable and never pauses. And nothing performed later in the batch reads it: moves, LKI and dies/leaves triggers look back
  at S0 (INT-3). Putting the unattaches first also keeps them out of `SbaBatchRemainder`: a 616.1 pause in a later move stages
  only moves and losses, exactly as today. **The pause/resume staging is not edited.**
- **INT-1:** an unattach changes state, so the fixed-point trap sees progress. It can't repeat, because an unattached Equipment
  has nothing to check.
- A host that left the battlefield gives no 704.5n action (§3: already unattached).

## 6. Layers: "equipped creature" (v06 §6.4, narrowed)

1. **Match.** `TeamMatches` needs the source's host. The caller (`EffectHooks`) computes `HostOf(src)` from state and passes it in
   `SelectorContext.HostId`. `Selectors.Matches` implements `relation:"host"` as `candidate is a permanent && candidate.Id ==
   ctx.HostId`, and the "no behaviour" throw at `Selectors.cs:76` loses `relation`. `HostOf` reads ids and zones only, never
   `Derived*`/`LayeredPT`, so **I21 holds** (its IL pin covers `Selectors`; `HostOf` is in `EffectHooks`).
2. **Application set and the running attach state.** The set is read **at each layer application** from the current state, never
   locked (611.3a). Attachment isn't a characteristic and no continuous effect writes it: only `AttachedEvent` and leaving the
   battlefield change it. So no layer effect can change "what it applies to" through the attach state. **613.8a: no dependency
   arises.** (a) An AE host static sits in layer 6 or 7c. (b) A same-layer effect could change its existence only by removing
   abilities from the Equipment, and no `staticAffected` word can match a noncreature artifact. **The 613.8a pass (`LayerPass`,
   layers 2/4) and `DependencyOrder` are not edited.** This argument has to be redone when Auras bring layer-4 host statics
   ("enchanted creature is a Zombie") or when an Equipment can be a creature.
3. **Timestamps (613.7a + 613.7e).** One helper, `EffectiveTimestamp(entry, state) = max(entry.Timestamp,
   src.AttachTimestamp)`, used at every site that orders entries: the `LayerEntriesFor` sort, the `EffectiveKeywords` sort, and the
   `LayerPass` timestamp order. In AE no layer-2/4 entry has an attached source, so the `LayerPass` change is a no-op. That is
   pinned by the existing A2 gate (applied lists unchanged) and lets Auras inherit 613.7e without another layers edit.
   `AbilityGroup` (same-application grouping in layer 6) keeps keying on the original `SourceObjectId#Timestamp`.
   Layer 7c is a sum, so the timestamp shows only in layer 6. Every AE effect is in layer 6 or 7c, so `LayerOf` doesn't change.
4. **Where it is read.** Combat and SBA already read `HasKeyword`/`LayeredPT`, so trample, first strike, lifelink and the 704.5f/g
   toughness from an Equipment work through the existing derived reads.

## 7. "Whenever equipped creature attacks": not in AE (needs slice E)

It needs E's trigger machinery in four places:
- `triggerSource` would have to accept `relation:host`. Today `Reduce` maps a trigger source to a scope word, and
  `self`/`you`/`each` can't say "my host".
- 508.1m collection would have to scan non-attacking permanents for triggers keyed to an attacker. Today the loop reads only the
  attacker's own `EffectiveTriggers`.
- The controller would come from the source (603.3a). Today `QueueTrigger` takes the attacking player, which is wrong when the
  host and the Equipment have different controllers (301.5d).
- Its LKI would describe the source, not the attacker.

All four are what E routes through `Selectors`. With E built, the trigger needs one table change: `relation` legal at
`triggerSource`.

## 8. Test plan

Every scenario calls `FuzzTests.ValidateState` and asserts replay-from-log equality. Ablations go through test seams of the
`TestSbaAblation` kind (internal, I1 IL scan updated).

| # | scenario (cards are test DSL v0.8) | asserts | ablation (must FAIL) |
|---|---|---|---|
| E1 | cast a noncreature artifact; a Hedron Archive shape: `{2}`,`{T}`, sacrifice self, draw two | enters (608.3); taps the turn it entered; draws 2 from LKI | — |
| E2 | equip +2/+0 & trample to my creature, attack | `AttachedEvent`; P/T and trample in combat damage | — |
| E3 | equip in combat / with a non-empty stack | rejected (602.5d) | — |
| E4 | equip targeting, then the target changes control in response (gainControl) | ability fizzles, not attached (608.2b, 301.5b) | no recheck → attaches to an opponent's creature |
| E5 | re-equip to the current host after a later layer-6 remover entered | no event, timestamp kept, keyword stays removed (701.3b) | always attach → new timestamp → keyword back |
| E6 | 613.7e: Equipment (flying grant) entered T0; an "each creature loses all abilities" static enters T1; equip at T2 | host has flying | entry timestamp only → no flying |
| E7 | host loses Creature (changeTypes static) → SBA | one batch: marker lists 704.5n first; unattached; after the static leaves, no bonus | no 704.5n → bonus returns when the host is a creature again |
| E8 | equipped creature dies to damage (704.5g) | LKI P/T include the bonus (S0); Equipment stays, `HostOf` null, no event | — |
| E9 | the same check gives a 704.5n unattach and a dying creature with two zone-change replacements | **both orders**: the unattach is logged once, before the pause; resume runs only the move remainder | — |
| E10 | creature changes control (gainControl) | stays attached, the bonus follows; only the Equipment's controller can equip (301.5d) | — |
| E11 | Equipment leaves while equip is on the stack | resolves, does nothing, no event | — |
| E12 | host bounced and replayed (400.7) | the new object isn't equipped | — |
| L1 | loader: equip keyword, `equippedCreature` statics, `targetCreatureYouControl` | supported; other host static nodes, enchant/livingWeapon/reconfigure, multi-type Artifact Creature rejected by name; the v0.5 `equippedCreature` reject row (both ways) | — |
| L2 | manifest ⇔ loader grid (0.2.19 proof, v0.6 form) | the equip expansion now passes as Implemented | — |
| I20 | IL scan | event appended only by the helpers; `AttachedTo` readers allowlisted | decoy direct append → FAIL |
| F | fuzz pool: one Equipment, one sacrifice-draw artifact | `FUZZ-REACH` gains `attached=`, `sba704_5n=`; 1000 games green | — |

Also: the A2 gate (layer applied lists) is unchanged, and the golden pre-0.3.0 logs replay to identical hashes (the new fields
are omitted at default). The compiler fixture (`oracle_v06_random.jsonl`) will change verdict on lines that use `Artifact`,
equip or host statics. The expected-diff is regenerated and every changed line is listed in the report, as in earlier slices.

## 9. Asks

1. **Artifact creatures.** AE as scoped supports single-type `Artifact` only. `CardKind` is single-valued, so "Artifact
   Creature" stays "multi-type cards not implemented". If many of the 64 `type:Artifact` cards are artifact creatures, multi-type
   support (a type set on `CardDefinition`, the casting/resolution/SBA readers) should be its own slice. Can the compiler's
   ranking split the 64?
2. **Host static on a host that stopped being a creature, before the SBA.** I match the attached permanent whatever its types
   (301.5a names "the creature an Equipment is attached to"; 611.3a). The window closes at 704.5n before anyone gets priority, so
   it shows only inside the same check, and I found no AE card where it does. Confirm, or rule it with an interpretation ID.
3. **v06 §12.10 still holds:** no 704.5n event for a host that left (701.3d), and the stale `AttachedTo` stays.
4. **One effective-timestamp helper at every ordering site, `LayerPass` included** (a no-op in AE, pinned by the A2 gate), rather
   than only the two sites v06 §6.4 named.
5. **Defer `LastKnownInfo.Attachments`** to its first reader (E: "whenever equipped creature dies").
6. **Contract fact for the compiler:** equip and host statics load only from v0.6+ files; v0.5 gains only the `Artifact` type.

## 10. Invariants touched

I2 (two new immutable fields, no collections); I3/I16 (new event with `Seq`, ids validated); I4 (pure applier); I6 (not a
hooked kind; walker allowlist unchanged); I11 (layer edits stay in `EffectHooks`, `LayerOf` and `DependencyOrder` unedited);
I12 (manifest from the tables); I13 (schema-diff run; I expect no new version); I19 untouched; **I20 new**; I21 (host id passed in
by the caller).

## 11. After AE (one line each)

- **Auras / Enchantment (next):** `Enchantment` type, `enchant` expansion, Aura cast/resolve (608.3c), 704.5m, host staged on
  `MoveResume` (v06 §7.3) and redirect-clearing. Reuses `AttachedTo`/`AttachedEvent`/`HostOf`/`relation:host`/613.7e from AE;
  layer-4 host statics redo the 613.8a argument of §6.2.
- **Attachment follow-ups** (the rest of the old plan, all attachment): living weapon (createToken then attach; I19 untouched),
  reconfigure (unattach node, `selfState`, 301.5c exception, needs artifact creatures), attach/unattach effects on another object,
  equip restrictions (702.6c). Depends on AE's state, event, `LegalEquipHost` and 704.5n.
- **Multi-type cards (artifact creatures), not attachment:** a type set instead of `CardKind`. Needed by reconfigure and most of
  the artifact count. Depends on AE only for the `Artifact` kind.
- **E (trigger scope):** non-self triggers ("whenever another creature you control dies"), batching, and trigger sources routed
  through `Selectors`. "Whenever equipped creature attacks/dies" then needs only `relation` at `triggerSource` and the LKI field
  of ask 5. Depends on AE for `HostOf`.
- **C (replacement scope/instead + enters-tapped family):** replacement `scope`/`instead` matching through `Selectors`, "enters
  tapped", "…unless you control…". No dependency on AE (artifacts that enter tapped load once C ships).
