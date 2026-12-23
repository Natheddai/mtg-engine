# E8a build notes

## Status
**Built, tested, pushed:** rows 1-10 and carried F4. All nine cards pass check-card at 0.36. Tests: `BatchE8aTests.cs`, `BatchE8aRowTests.cs` (one block per row, each with an ablation), shapes `data/shapes/e8a-*.json`.
**Row 10 (Bifur), as built:** `EffectHooks.ExtraTriggers` is the one reader; `QueueTrigger` queues the additional instances, never for a delayed or reflexive trigger. Inside a simultaneous event they wait in the group (`TriggerGroup.Queued`) until `DetectWatchers` has checked the story, so Bifur entering with other permanents (search, myriad tokens) is doubled: the open case is solved. Leaves triggers count on the look-back state (603.10a). Ward is collected as a cost here (D29), so a Dwarf's is paid once more (`WardPayment`); `PermanentView.Ward` still shows the plain cost.
**Declared limits:** mass returns from exile (EngineZoneReturns.cs) open no trigger group, so there a watcher sees each entrant on its own, before and after row 10; a sacrifice cost with count above 1 must be the ability's only cost (row 5); castAsThoughFlash is `players: you`, `whileSourceRemains`, no `while` (row 7); the card that died returns only to hand, one creature per trigger (row 4). The checker does not drive Koll's dies trigger (no equipped probe) nor the flash permission; the row tests do.
**Found, not of this slice:** the manifest allows a triggered `addCounters` target `of: player` with card types, a shape with no meaning; the loader refuses it (one line in the row 10 test skips it).
**Known limits, for the report (the reviewer must see them):**
1. Ward on a Dwarf doubled by Bifur is charged twice, while the player view (`PermanentView.Ward`) shows the normal cost.
2. Several cards returning from exile at once are seen one at a time by "whenever another enters" triggers (read from the code, not tested).
3. The capabilities list allows a "+1/+1 counter on a player" shape that the loader refuses.
4. "Sacrifice five" (a sacrifice count above 1) must be the ability's only cost.
**Full non-fuzz suite at 1831897:** 1335 tests, 1334 passed, 1 failed, 0 skipped. The failure was `Test_PS15_LogReaders_Listed`: row 4's `DiedCardInGraveyard` was an unreviewed log reader. Reviewed: it stopped at the preview's start, so a preview begun with Koll's trigger on the stack lost the card. It now reads that public move, guarded like `LastKnownFromLog`, is listed, and has a test (`Test_E8a_Row4_PreviewSeesTheEarlierDeath`).
**Carried F2 (review f4da175), done:** `ManifestOracle.cs` refuses a search filter whose `of` isn't `card`, a search without exactly one of destination/destinations, and protection without `from` (or without exactly one of colors/quality); `OlderGaps` is gone. Found with it: the E7a and E8a mutation helpers could judge a card's token instead of the card (Magda); fixed. `ManifestOracle.cs` changed, so refresh `contract/oracle/ManifestOracle.cs.txt` at the finish.
**Re-run after those fixes:** the 293 tests that use the oracle, the preview, the batch E7a/E8a files, vocabulary and invariants: all pass; the single-assembly build has 0 warnings. Reading only from the preview's start again makes the new preview test fail (ablation).
**Not run:** fuzz (CI's), and the suite after the merge.
**At the finish (shared files):** `Batch8aSince`, JSON schema for every new field (`additionalLand`, `storied`, `enduringStory`, `anyTypes`/`token`/`attachedBy` at affected, sacrifice `count`, search `anyOf`, `extraTrigger`, `castAsThoughFlash`/`spells`/`players: you`, noncreature tokens), `capabilities.json`, PlayerApi minor version (`SeatView.HasEnduringStory`) and its docs, `BLOCK_MAP.md`, contract, dist, report. Check the doc comments near `EnduringStoryEvent` in Events.cs. Delete this file.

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
