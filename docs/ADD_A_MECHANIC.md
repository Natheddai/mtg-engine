# Adding a mechanic

Read the nearest existing one first: find it in `docs/CODE_MAP.md` (`## <kind> <name>`) and copy its path through these files.

## Files, in the usual order
1. `Cards.cs` — the enum member or record field the card definition carries.
2. `Dsl.cs` — loading; the version constant in `DslVocabulary` for the open DSL version. A new `CardEffect` goes in both classification switches.
3. `DslV06Tables.cs` (manifest and checker tables), then `DslV06.cs` only if the checker needs a new rule.
4. Rules — a new file named after the mechanic (`EngineWard.cs`, never a slice or batch name), or the file the map shows.
5. `Describe.cs` — the sentence a player reads.
6. `EnginePreview.cs` — only for a new test seam (its field table) or hidden information.
7. `src/schema/card-dsl.v0.N.json` (the open version), `ManifestOracle.cs`, then `tools/update-contract.sh`.
8. Tests, in a file named after the mechanic.
9. `python3 tools/code-map.py`. If a column is missing or wrong, tag the code: `// map: effect tap`.

An effect on one permanent a card describes ("tap target artifact you control") is a row in `DescribedTargets.cs`, not a new shape (D127).
An effect that works alone joins lists of two or three by a row in `ComposedEffects.cs` and its lowering there (D132).
An effect on "all" or "each" of a described group is a row in `DescribedGroups.cs` and a case in its `Lower` (D133).

## One recent example of each kind
| Kind | Map entry | What it shows |
|---|---|---|
| effect | `effect proliferate` | a resolution-time choice with its own request and submit |
| trigger | `trigger leavesGraveyard` | a "one or more" trigger detected from zone changes |
| static | `static extraTrigger` | a rule static read where the rule applies |
| keyword | `keyword storied` | a keyword the rules read, with its `Since` version |
| cost | `cost removeCounters` | refusal reason, then payment |

## Easy to forget
- A new request type or staged choice: `FuzzTests.ValidateState`'s staging guards.
- A new method that reads `_log`: `PreviewTests.Test_PS15_LogReaders_Listed`.
- A new shape file: its prefix in `ShapeFilePrefixes`; a card that needs company or mana: `ShapePartners` (FuzzTests.cs). A regrouped pool changes which games play which cards.
- A new reach floor: `FuzzTests.CheckReachFloors`.
- A new DSL version: the "next minor" in `DslTests.Test_Dsl_VersionRejected`.
- `eventAmount`/`triggerObject` need `amounts`/`objects` passed to `QueueWatcher`.
- The single-assembly build has no implicit usings.

## Routine tests (every mechanic)
- Loads, and each refusal is named: loader and manifest oracle agree on mutations (`BatchE7aTests.Test_E7a_Mutations_*`).
- `describe` gives the printed sentence.
- Each scenario calls `FuzzTests.ValidateState` and asserts replay-from-log equality.
- A 616.1-relevant change: both orders.
- Run them: `dotnet run --project src/MtgEngine.Tests -- only <Class>.`
- Short random run: `dotnet run --project src/MtgEngine.Tests -- fuzz-games 0 20 /tmp/games.json`
