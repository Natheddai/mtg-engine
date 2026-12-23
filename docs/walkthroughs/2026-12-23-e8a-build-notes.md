# E8a build notes

## Status
**Built: row 8, whole (Explore).** Spell effect-list node `additionalLand` (`{count, target: you}`; shape `additionalLand.you`, since `Batch8aSince` "0.36" in Dsl.cs), alone or anywhere in an untargeted list; modelled on `scry`, not on `cantCast`, so HardeningTests needs no change. `CardEffect.AdditionalLand` appends `AdditionalLandEvent` (EngineLists.cs); `HasLandPlayLeft` (EngineE8a.cs) is the one reader. Not built: a triggered or activated one. Tests: `only E8a_` (8), shape file `e8a-explore.json`; `BatchE7aTests.Mutants` is now internal, reuse it for new shapes. 218 tests of the 28 loader, checker, preview and batch files pass; the full suite and fuzz were not run.
**At the finish:** the JSON schema has no `additionalLand` yet, and `capabilities.json` is out of date (both are shared files).
**Row 9 found:** three places refuse it: `power`/`toughness`/`types` specs (DslV06Tables.cs 481-487: `types` implements only Creature), the "missing" check (DslV06.cs 442), and `TryTokenDef` (Dsl.cs near 2751-2757: creature tokens only, integer power needed).
**Row 9, code in, NOT tested in play:** `FieldSpec.CreatureOnlySince` (DslV06Tables.cs) and `noncreature` in `Check` (DslV06.cs); `TryTokenDef` takes one-type Artifact tokens without power. It builds; check-card on `e8a-iron-hills-blacksmith.json`: "outcome":"unsupported", the same card at 0.35: "outcome":"unsupported". No test class was run.
**Row 9 still refused, fix first** (the shape file fails until then): "reason": "keyword \u0027double strike\u0027 unknown",
**Row 9 left:** `ManifestOracle.cs` (missing check line 498, strlist `implemented` near 574) and the manifest writer don't know `creatureOnlySince` or a list's `implementedSince`, so oracle comparisons may fail; `TryTokenDef` doesn't gate Artifact for files older than 0.6; Describe `TokenPhrase` for the Axe is unread; tests to write (enters trigger, Axe has no P/T, equip {2} gives +1/+0, replay, `ValidateState`, `BatchE7aTests.Mutants`, ablation).
**Not started:** rows 1-7, 10, carried F4.

For the session that builds `rulings/ENGINE-2026-12-23-e8a-storied-statics.md`. Read from the code at `f4da175`; nothing below is built or tested unless Status says so. Delete this file when the slice is finished.

## Where each row goes
1. **Story.** Add `Storied` to `Keywords` (Cards.cs; `DslVocabulary.Keywords` is reflected from it) and to `KeywordsSince`; a `PlayerState` flag set by a new event, modelled on `CastProhibitedEvent` / `CantCastThisTurn` (Events.cs, omitted from JSON when false) but never reset. Check for it:
   - first thing in `DetectWatchers` (EngineWatchers.cs), which `WatchMove`, `WatchCreated` and `CloseGroup` all reach;
   - for other changes, after `CommitLogged` and before `DetectB2Triggers` in `Append`, and in the `AppendReplaced` commits, only when `_group == null`.
   - Don't check on a move or token event itself inside `CommitLogged`: `CopiedEvent` comes after the move, so an artifact entering as a nonartifact copy would count wrongly.
   - `DetectZoneTriggers` (an object's own enter triggers) runs BEFORE `WatchMove`. Bifur entering third needs the story first, so check before that call too, when no group is open. Inside a group the count waits for `CloseGroup`; how Bifur's own trigger is doubled there is still to be decided.
   - Skip everything when no card in the database has storied (speed).
2. **Condition.** `enduringStory` in `conds` (DslV06Tables.cs, near line 430), position `while`; make it `whole` in the reducer (DslV06.cs, near 1425) so it rides as `whileV06`; answer it in `EffectHooks.StaticConditionHolds` from the source controller's flag (safe in the layer 2/4 pass: it reads no characteristics). `attackCost`: `TryRuleStatic` (Dsl.cs, near 1244) refuses `while`; add a condition to `RuleStaticDef` and read it in `AttackCostOf`. The total is already locked when declared (`RequestAttackCost`). Describe: `CondPhrase` and the attackCost line.
   - `filteredAffected` (DslV06Tables.cs, near 1469) needs `anyTypes`, `token` and `attachedBy`, each version-gated.
3. `TeamMatches` (Effects.cs, near 171) builds its view with controller, types and subtypes only: rows 2-3 must fill `IsToken` and `Attached` there, or they match nothing.
4. `LkiAttachmentView` already gives a dies trigger its attachments' printed types. Only `moveZone` on `triggerObject` is missing (EffectListShapes / zoneReturns, triggered).
7-8. Cast permission: one reader next to `CastProhibited` (EngineCastLimits.cs). Land limit is read in two places: Engine.cs near 3596 and 4320.
9. `createToken` requires `power` for every token; relax it for noncreature types only.
5, 6, 10 and carried F4: not looked at yet.

## Draft card shapes
Real mana costs. All nine are refused at `f4da175`; spellings for new shapes are proposals. Once a card passes, it becomes a file in `data/shapes/`.

```json
{"schemaVersion":"0.36","cards":[{"id":"bifur_melodic_rider","oracleId":"bifur-melodic-rider","name":"Bifur, Melodic Rider","manaCost":"{4}{R/W}{R/W}","types":["Creature"],"supertypes":["Legendary"],"subtypes":["Dwarf","Bard"],"power":4,"toughness":5,"keywords":["storied"],"abilities":[{"kind":"static","static":"extraTrigger","affected":{"of":"permanent","mode":"each","subtypes":["Dwarf"],"controller":"you"},"duration":"asLongAs","while":{"condition":"enduringStory"}},{"kind":"triggered","trigger":{"on":"entersBattlefield","orOn":["attacks"],"source":{"self":true}},"effects":[{"node":"addCounters","kind":"p1p1","count":1,"target":{"of":"permanent","mode":"target","types":["Creature"]}}]}]}]}
```

```json
{"schemaVersion":"0.36","cards":[{"id":"dain_lord_of_the_iron_hills","oracleId":"dain-lord-of-the-iron-hills","name":"Dáin, Lord of the Iron Hills","manaCost":"{1}{W}","types":["Creature"],"supertypes":["Legendary"],"subtypes":["Dwarf","Noble"],"power":2,"toughness":2,"keywords":["vigilance","storied"],"abilities":[{"kind":"static","static":"attackCost","cost":"{1}","defender":"you","affected":{"of":"permanent","mode":"each","types":["Creature"]},"duration":"asLongAs","while":{"condition":"enduringStory"}}]}]}
```

```json
{"schemaVersion":"0.36","cards":[{"id":"explore","oracleId":"explore","name":"Explore","manaCost":"{1}{G}","types":["Sorcery"],"spell":{"effects":[{"node":"additionalLand","count":1,"target":{"controller":"you","of":"player"}},{"node":"draw","count":1,"target":{"controller":"you","of":"player"}}]}}]}
```

```json
{"schemaVersion":"0.36","cards":[{"id":"fili_the_pathfinder","oracleId":"fili-the-pathfinder","name":"Fíli the Pathfinder","manaCost":"{3}{W}","types":["Creature"],"supertypes":["Legendary"],"subtypes":["Dwarf","Scout"],"power":2,"toughness":2,"keywords":["storied"],"abilities":[{"kind":"static","static":"modifyPT","power":1,"toughness":1,"affected":{"of":"permanent","mode":"each","types":["Creature"],"controller":"you"},"duration":"asLongAs","while":{"condition":"enduringStory"}},{"kind":"triggered","trigger":{"on":"entersBattlefield","source":{"anyOf":[{"of":"permanent","self":true},{"of":"permanent","controller":"you","subtypes":["Dwarf"],"token":false,"other":true}]}},"effects":[{"node":"createToken","name":"Dwarf","types":["Creature"],"subtypes":["Dwarf"],"power":2,"toughness":2,"colors":["R"],"count":1,"target":{"controller":"you","of":"player"}}]}]}]}
```

```json
{"schemaVersion":"0.36","cards":[{"id":"iron_hills_blacksmith","oracleId":"iron-hills-blacksmith","name":"Iron Hills Blacksmith","manaCost":"{1}{W}","types":["Creature"],"subtypes":["Dwarf","Artificer"],"power":1,"toughness":1,"keywords":["double strike"],"abilities":[{"kind":"triggered","trigger":{"on":"entersBattlefield","source":{"self":true}},"effects":[{"node":"createToken","name":"Axe","types":["Artifact"],"subtypes":["Equipment"],"colors":[],"abilities":[{"kind":"static","static":"modifyPT","power":1,"toughness":0,"affected":{"of":"permanent","relation":"host"},"duration":"whileSourceRemains"},{"kind":"keyword","keyword":"equip","costs":[{"cost":"mana","amount":"{2}"}]}],"count":1,"target":{"controller":"you","of":"player"}}]}]}]}
```

```json
{"schemaVersion":"0.36","cards":[{"id":"koll_the_forgemaster","oracleId":"koll-the-forgemaster","name":"Koll, the Forgemaster","manaCost":"{R}{W}","types":["Creature"],"supertypes":["Legendary"],"subtypes":["Dwarf","Warrior"],"power":2,"toughness":2,"abilities":[{"kind":"triggered","trigger":{"on":"dies","source":{"of":"permanent","controller":"you","types":["Creature"],"token":false,"other":true,"attachedBy":{"anySubtypes":["Aura","Equipment"]}}},"effects":[{"node":"moveZone","destination":"hand","target":{"of":"permanent","ref":"triggerObject"}}]},{"kind":"static","static":"modifyPT","power":1,"toughness":1,"affected":{"of":"permanent","mode":"each","types":["Creature"],"controller":"you","token":true,"attachedBy":{"anySubtypes":["Aura","Equipment"]}},"duration":"whileSourceRemains"}]}]}
```

```json
{"schemaVersion":"0.36","cards":[{"id":"magda_brazen_outlaw","oracleId":"magda-brazen-outlaw","name":"Magda, Brazen Outlaw","manaCost":"{1}{R}","types":["Creature"],"supertypes":["Legendary"],"subtypes":["Dwarf","Berserker"],"power":2,"toughness":1,"abilities":[{"kind":"static","static":"modifyPT","power":1,"toughness":0,"affected":{"of":"permanent","mode":"each","types":["Creature"],"subtypes":["Dwarf"],"controller":"you","other":true},"duration":"whileSourceRemains"},{"kind":"triggered","trigger":{"on":"becomesTapped","source":{"of":"permanent","controller":"you","subtypes":["Dwarf"]}},"effects":[{"node":"createToken","predefined":"Treasure","count":1,"target":{"controller":"you","of":"player"}}]},{"kind":"activated","costs":[{"cost":"sacrifice","selector":{"of":"permanent","controller":"you","subtypes":["Treasure"]},"count":5}],"effects":[{"node":"search","library":"you","filter":{"of":"card","anyOf":[{"types":["Artifact"]},{"subtypes":["Dragon"]}]},"shuffle":"after","destination":"battlefield"}]}]}]}
```

```json
{"schemaVersion":"0.36","cards":[{"id":"sigardas_aid","oracleId":"sigardas-aid","name":"Sigarda's Aid","manaCost":"{W}","types":["Enchantment"],"abilities":[{"kind":"static","static":"castAsThoughFlash","player":"you","spells":{"of":"spell","anySubtypes":["Aura","Equipment"]},"duration":"whileSourceRemains"},{"kind":"triggered","trigger":{"on":"entersBattlefield","source":{"of":"permanent","controller":"you","subtypes":["Equipment"]}},"effects":[{"node":"attach","attachment":{"of":"permanent","ref":"triggerObject"},"to":{"of":"permanent","mode":"target","controller":"you","types":["Creature"]},"optional":true}]}]}]}
```

```json
{"schemaVersion":"0.36","cards":[{"id":"thorin_oakenshield","oracleId":"thorin-oakenshield","name":"Thorin Oakenshield","manaCost":"{R}{W}","types":["Creature"],"supertypes":["Legendary"],"subtypes":["Dwarf","Noble"],"power":3,"toughness":2,"keywords":["trample","storied"],"abilities":[{"kind":"static","static":"grantKeyword","keyword":"ward","cost":"{1}","affected":{"of":"permanent","mode":"each","anyTypes":["Artifact","Creature"],"controller":"you"},"duration":"asLongAs","while":{"condition":"enduringStory"}}]}]}
```
