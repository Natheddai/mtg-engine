# Engine invariants (25)

Read this first, with `docs/ARCHITECTURE.md` and `CONTRIBUTING.md`.
Every item is pinned by an executable test in `src/MtgEngine.Tests/InvariantTests.cs`
whose name cites the item number (e.g. `Test_Inv05_...` pins I5) — a failure
points at the rule broken. Process halves (changelog review) are enforced by
`CONTRIBUTING.md`. Adjusted only where the code contradicts an item; any such
adjustment is recorded here, never made silently. No contradictions found at
adoption (2026-11-12, engine 0.2.14): the list below matches the code as built.

Each item carries a `### I<n> — ...` heading (added 2026-11-26, session-start
overhaul v2.3). `CLAUDE.md`'s Hard rules section quotes these headings
verbatim — the docs lint (`.github/workflows/docs-lint.yml`) fails if Start
drifts from them. To retire or supersede an item: keep its heading, add one
line under it (`Superseded by I23 (2026-12-01)` or `Retired: <reason>
(date)`), and drop its one-liner from Start. Reference never contradicts
itself silently.

### I1 — No network, filesystem-at-runtime, clock, or LLM dependencies
- I1. No network, filesystem-at-runtime, clock, or LLM dependencies. The engine
  library takes in-memory strings/lists and returns values; all randomness comes
  from the seeded `RngState` in `GameState` (SplitMix64, consumed only by
  shuffle + coin flip). Boundary: only the headless CLI entries
  (`Describe.RunFile`, `CheckCard`, `SchemaDiff`, test helpers) touch the
  filesystem, with embedded fallbacks where a file may be absent. Since 0.2.18
  `Test_Inv01` pins this from IL: `Describe.RunFile` is the only engine-library
  method allowed to reference `File`/`Directory`/`FileStream`, and no engine
  method may reference `DateTime.Now/UtcNow/Today`, `Environment.TickCount`,
  `Stopwatch`, `System.Random` or `Guid.NewGuid`. Since 0.3.0 (F5) the same scan
  forbids any engine-library method from setting the test-only seams `TestEmitHook`,
  `DslLoader.LegacyCrossCheck`, `DslLowering.TestPostLower` or (0.3.1)
  `GameEngine.TestCostStepRewrite` (all `internal`).

### I2 — State is immutable
- I2. State is immutable. Every change is an event appended to the log
  (`GameState`/`PlayerState`/`GameObject` are records; the applier folds with
  `with`, never mutates). Since 0.3.4 (D1) `Test_Inv02_StateTypesHoldNoMutableCollection` walks every type reachable from
  `GameState` (generic arguments, nullables, engine subtypes) and fails on any `List`, `Dictionary`, `HashSet` or array
  member; no allowlist. The ten members it found (`ContinuousEffectEntry` colors/types/subtypes/`AffectedIds`, `CopyEntry`
  exceptions, `StackItem.Effects`, `AbilityEffect.Choice`) are `ImmutableArray<T>?` (same JSON; golden logs unchanged).

### I3 — Events are facts, never commands
- I3. Events are facts, never commands. Each carries a sequence number (`Seq`),
  a cause (`CauseStackId`/reason), and explicit object IDs. IDs are never
  generated inside event appliers — every applier validates stated IDs against
  watermarks (`NextObjectId`/`NextStackId`/`NextTriggerId`/`NextReplacementId`/
  `NextCopyId`) and throws on mismatch; tampered IDs fail loudly.

### I4 — Applying an event is a pure mechanical update
- I4. Applying an event is a pure mechanical update and consults no rules logic.
  The log alone rebuilds the state: `RebuildFromLog` takes only the event list
  (no card database) and reproduces the live state bit-for-bit.

### I5 — Every zone change is one event shape
- I5. Every zone change is one event shape: `ObjectMovedZoneEvent` (old ID, new
  ID, source zone, destination zone, cause, reason, last-known information).
  Creations (`TokenCreatedEvent`, `SpellCopiedEvent`, `CopiedEvent`) are facts
  about new objects, not moves; nothing else relocates objects between zones.

### I6 — Every draw, damage, life, and zone change passes through the single pre-event hook
- I6. Every draw, damage, life change, and zone change passes through the single
  pre-event hook: plain commits via `EffectHooks.Propose`, the four routed kinds
  via `ReplacementEngine.CandidatesFor`/`Apply`/`ApplyOrdered` inside
  `AppendReplaced`/`SubmitReplacementOrder` — the only two commit paths. Since
  0.2.18 `Test_Inv06` also pins it from IL: every engine method that constructs
  a draw/damage/life/zone-move event calls `AppendReplaced`; allowlisted:
  `TestSetLife` and `RebuildProposed` (its commit goes through `ApplyOrdered`).

### I7 — Pending triggers live in state, and trigger creation is logged
- I7. Pending triggers live in state (`QueuedTriggers`, `DelayedTriggers`), and
  trigger creation is logged (`TriggerQueuedEvent` cites the triggering `Seq`;
  every `TriggerPlacedEvent` pairs with a queued fact).

### I8 — Every decision and every shuffle result is logged
- I8. Every decision (request and answer) and every shuffle result is logged:
  answers as `DecisionLoggedEvent`, shuffles as `LibraryShuffledEvent` (full
  resulting order + resulting RNG state). The choices of a repeated loop (D126) are logged the same way,
  marked `ByLoop`; of a list of options the request keeps only those chosen.

### I9 — No per-card code
- I9. No per-card code. Cards are DSL data only. Unknown or unimplemented
  constructs load with `Supported=false` plus a reason naming the construct —
  never a crash, never a silent no-op — and casting one returns a `Rejection`.

### I10 — Derived characteristics are computed, never cached inside objects
- I10. Derived characteristics are computed, never cached inside objects.
  `GameObject` stores only identity/location/counters/markers; power/toughness,
  keywords, types, and colors are derived live (`LayeredPT`, layer-6/4/5 views). Since 0.3.4 (D1 Part B) the layer-2/4
  pass is memoised per `GameState` outside objects and state (`EffectHooks.LayerPass`, a `ConditionalWeakTable`); the memo
  only affects speed (`Test_D1Layer_MemoBypassed_SameResults`). Since 0.3.78 (D115) a second memo beside it, `ReadMemo` (`LayerReadMemo.cs`), keeps what
  the layer module worked out in one state: an object's layer 5 to 7 entries, keywords and power/toughness, and the answer of a static condition. It serves
  only the state's own object and is never carried to another state (`LayerReadMemoTests`, with that ablation). A test switch that a layer read depends on
  is set through `EffectHooks.AnewAfter`, which drops what was kept. Since 0.3.88 (D122) tokens of one group (I25) share the memo's answers. Which tokens are
  a group may be carried from one state to the next, because it holds only what the state's records say; an answer that was worked out never is.

### I11 — Layer, replacement, and SBA logic each live in one designated module
- I11. Rule logic for layers, replacement effects, and state-based actions lives
  only in its designated module: layers in `EffectHooks` (`LayerOf`,
  `LayerPass` (613.8a-c for layers 2 and 4, battlefield-wide; D1 Part B), `LayeredPT`), replacement in `ReplacementEngine` +
  `ReplacementOrder.cs`, SBA in `GameEngine` (`RunSbaOnce` pass; the fixed-point check in `SbaStep`, its only caller). No second
  `LayerOf` definition exists in the assembly. Behaviour is pinned too: `Test_Inv11_LayerPassIsTheOnlyLayer24Ordering` (IL:
  the 613.8 ordering is reached only through `LayerPass`; `LayerEntriesFor` refuses layers 2/4; applied lists do not depend on
  the state's list order) and `Test_Inv11_SbaFixedPointLivesNextToRunSbaOnce` (IL: `SbaStep` is the only caller of `RunSbaOnce`).
  Cost totals (0.3.21, D53) live in `Costs` (`SpellTotal`, `AbilityTotal`; 601.2f, 602.2b): pinned by
  `Test_Inv11_CostTotalsLiveInCosts` (IL: only `Costs` and `EffectHooks.EffectiveCostModifiers` read a card's or (0.3.22) an ability's cost modifiers;
  the engine's total-cost sites delegate to `Costs`).

### I12 — The capabilities manifest is generated from the dispatch tables
- I12. The capabilities manifest is generated from the interpreter's dispatch
  tables (`DslCapabilities` serializes `DslVocabulary`, the tables the loader
  consults — never a hand copy). Since 0.2.19 this covers every manifest key:
  the loader reads the table (card types, supertypes, spell triples, effects per
  ability, activated shapes, ward, unsupported card keys), and `effectTargets`
  is derived from the triples.

### I13 — Schema changes follow semantic versioning
- I13. Schema changes follow semantic versioning, with a changelog entry. A
  schema version is bumped whenever the machine schema-diff tool would report
  `versionOk: false` against the prior version — a new field is never silently
  absorbed into an existing version name (precedent: the 0.2→0.3 split, when the
  `mode` addition failed the 0.2 gate).

### I14 — Format data is data, not per-card code
- I14. Format data (ban lists, legality, bracket and game-changer lists) is
  *data, not per-card code*: it never appears on `CardDefinition` or in card
  logic. Source of truth: `src/data/formats.json`. `Formats.EmbeddedJson` is the
  engine's copy of that file (I1 forbids reading it at runtime); the loader is
  `Formats`, and `Test_Inv14_*` fails if the file is missing or the two differ.

### I15 — Illegal actions return a rejection, never an exception
- I15. Illegal actions return a human-readable rejection, never an exception.
  `SubmitDecision` returns `SubmitResult.Fail(reason)` for illegal play
  (wrong player/stale request/illegal targets/unpayable/unsupported);
  exceptions are reserved for programmer misuse (bad construction) and internal
  engine bugs (fail-hard, e.g. the 614.5 depth cap).

### I16 — A committed event's log position always matches its Seq order
- I16. A committed event's physical log position always matches its `Seq` order:
  the full log's `Seq` values are strictly ascending by position — on every
  commit path, including replacement-routed and paused ones (checked in
  `ValidateState` on every game, plus dedicated replacement/pause scenarios).

### I17 — A copy ceases to exist rather than moving to a zone
- I17. A copy of a spell or ability ceases to exist rather than moving to any
  zone when it leaves the stack (CR 707.10a) — never routed through an ordinary
  zone-change path. The copy's stack object is flagged `IsCopy`; every off-stack
  path skips the zone move and the pop deletes the still-present object.
  The copy of a prepare spell (723.3a, D119) is made in exile, not moved there: it
  lies there exactly while one prepared permanent names it, and `ValidateState` checks both ways.

### I18 — A paused decision's outcome is computed fresh at resume
- I18. A paused decision's committed outcome, and every downstream follow-up
  that reads it, are computed fresh at resume time from the player's actual
  answer — never from a value captured before the choice was known. Proposals
  are unsequenced (`TargetEventSeq == 0`, nothing logged); the main `Seq` is
  reserved fresh at resume, the main event commits first, and `DecisionLogged`
  lands after the applied facts (audit position).

### I19 — Token creation is a replacement sink
- I19. Token creation is a replacement sink. `TokenCreatedEvent` never routes
  through `AppendReplaced` / `ReplacementEngine.CandidatesFor` (or `Apply`,
  `ApplyOrdered`, `TryApplyOne`): every construction site commits through plain
  `Append`, and no replacement routing method has a token arm. This is what
  makes the cross-kind instead edges (draw→token, damage→token) terminate by
  construction. Any slice that routes token creation (e.g. token doubling, or living
  weapon's token creation if it is ever routed) must first **re-prove**
  instead-chain termination in a written walkthrough. Pinned
  behaviourally (live draw/damage entries never apply to a token; candidates
  for a token event are empty) and structurally from the engine's IL, because
  with zero candidates `AppendReplaced` commits exactly like `Append`, so a
  routing change alone is invisible behaviourally. Added 0.2.17. The copy of a
  permanent spell that becomes a token as it resolves (608.3f, D116) is not a
  creation: it is the entry of a resolving spell, a zone change like any other,
  and writes no `TokenCreatedEvent`.

### I20 — Attachment state has one writer and one reader
- I20. Attachment state has one writer and one reader. `AttachedEvent` is
  appended only by `GameEngine.AttachObject` / `UnattachObject` (a direct
  `Append`, never routed: no replacement can match "would attach", so I19 and
  the instead-chain are untouched). `GameObject.AttachedTo` is read only through
  `EffectHooks.HostOf` (plus the applier, serialization and `ValidateState`), so
  "attached" always means `HostOf != null`: a host that left the battlefield
  leaves a stale id that reads as unattached (701.3d, no event). Attach legality
  (301.5, 301.5c, 701.3b) is decided only by `LegalEquipHost`, called from equip
  resolution and the 704.5n gather. Pinned by `Test_Inv20_AttachmentStateHasOneWriterAndOneReader`
  (IL scan over the engine; a decoy that appends the event directly is reported).
  Added 0.3.5 (slice AE, ruling f6ebf39).
  0.3.64 (D98, Auras): `AttachedTo` has a second writer, the move event of an
  Aura that enters: its `NewObject` carries the host, written only by
  `Auras.WithHost`; the applier copies it and sets the timestamp (613.7e). No
  `AttachedEvent` is ever made for an Aura, which never becomes unattached and
  stays: 704.5m moves it to the graveyard. What an Aura may enchant (303.4a,
  303.4c-d, 702.16c) is decided only by `Auras.LegalHost`, called from the cast,
  the entry pass (`Auras.Entry`) and the 704.5m gather. `HostOf` stays the one
  reader. The same test scans both, with a second decoy that writes a host.

### I21 — Selector evaluation reads only the characteristics view
- I21. Selector evaluation is a pure function of an explicit **characteristics
  view** (controller, types, P/T) computed up to what the calling layer entry
  needs. It never calls `EffectHooks.Derived*` or `LayeredPT`: from a layer-N
  entry that would recurse (`DerivedTypes` -> `LayerEntriesFor` ->
  `EntryAppliesTo` -> `Matches` -> `DerivedTypes`), violating I15. A lowered
  `controller:"you"` keeps the source's *stored* controller. Declared 0.3.0
  (slice A1), pinned in A2 by `Test_Inv21_SelectorsReadOnlyTheCharacteristicsView`:
  no `Selectors` entry point takes game state, and nothing reachable from it
  (transitively, through calls and lambdas) calls `Derived*`, `LayeredPT` or
  `LayerEntriesFor`; a decoy shows the scan catches an indirect call. (I20 is
  reserved for D1.)

### I22 — Watcher triggers fire once per trigger group
- I22. Watcher triggers (a `trigger.source` over other permanents) are detected
  once per trigger group, after its last member commits (one group = one event,
  INT-4: an SBA batch, a destroyAll resolution, a `CreateTokens` call, a single
  move; 0.3.8: a declaration of attackers, a combat damage step, a damage
  instruction). Leaves/dies watchers read only the group's S0 and the movers' logged
  `LastKnownInfo` (603.10a), never live state or `HostOf`; enters watchers read
  the state after the group (603.6a). Declared 0.3.7 (slice E1), pinned by
  `Test_Inv22_LeaveWatchersReadOnlyS0AndLki` (IL scan of the leaves arm, with a
  control and a decoy) and three ablations in `WatcherTests` (per-move detection
  breaks T09, live look-back breaks T30, per-member "one or more" breaks T29).

### I23 — Who controls a permanent is its derived controller
- I23. Who controls a permanent is its derived controller (layer 2, 613.1b),
  read through `EffectHooks.DerivedController` (or its site-group wrapper
  `EffectHooks.Ctl`). No engine method reads the stored
  `GameObject.ControllerIndex` except the allowlist: `GameObject`'s own members,
  `EventApplier` (appliers write and carry it), the layer-2 derivation
  (`EffectHooks.Derive24`, `DerivedController` itself, `AppliesInPass`, `GivesController`, `ComputeLayerPass`,
  and lambdas compiled from them), the ablation seam
  (`EffectHooks.StoredForAblation`), and the construction sites that carry the
  stored base into a new object (`GameEngine.AppendReplaced`, `RebuildProposed`,
  `MoveZone`). LKI records the derived controller (603.10, 0.3.9). Declared 0.3.9
  (ruling 7a205ad), pinned by `Test_Inv23_NoStoredControllerReadsOutsideAllowlist`
  (IL scan of every method in the engine assembly, with a control and two decoys:
  a direct read and a read inside a lambda) and nine site-group ablations in
  `ControllerSweepTests` (`EffectHooks.TestStoredController`).

### I24 — A preview never changes the game
- I24. A preview never changes the game. `PreviewCombat`, `PreviewBlocks` (PlayerApi
  1.5.0, D67), `PreviewLoop` (1.39.0, D126) and `PreviewStack` (1.44.0, D131) run on a sandbox `GameEngine` built by its own constructor: a new state
  (the real one with every card the asking seat may not see replaced by a placeholder,
  and a fixed random stream), a copy of the log, fresh engine memory, and the staging
  fields null (a preview is refused while any is set). The real engine is only read:
  its state, log, sequence, pending request and random stream are the same after a
  preview. Declared 0.3.41 (ruling combat-preview, review bb8ae06), pinned by
  `Test_Inv24_PreviewNeverChangesTheGame` (IL: the entry points store no engine field
  and call no writer, with a control; behavioural: the real engine unchanged after a
  bushido preview), every `PreviewTests` preview checked the same way, and the ablation
  `Test_PS15_Ablation_OnRealEngine_Fails`. Every engine field is named in
  `SandboxFieldTable` (`Test_PS15_EngineFields_EveryFieldByName`).

### I25 — Groups of identical tokens change speed only
- I25. Groups of identical tokens change speed only (D122, `TokenGroups.cs`). Every token stays its own object with its own id. The index of which tokens are
  the same, and the lists beside it (what is attached to whom, hone counters, what changes costs, what watches for an event), sit beside a `GameState`,
  never in it, in an event or in the log, and hold stored facts only, never a worked-out answer (I10). A loop may ask one member for all only where nothing
  it reads can differ between members: what the key holds, and what makes a permanent alone. When in doubt, alone. A list may name too many; the
  caller asks each one what it has now. A new record member that holds an object id is accounted for in `Test_Groups_EveryIdInTheState_IsAccountedFor`,
  and a newly converted loop adds its answer to `GameEngine.TestAnswersOf`. Pinned by `Test_Inv25_GroupsAreBesideTheState` and `TokenGroupTests`
  (each member's own answers worked out as before groups, the carried index against one built anew after every event, one test a row of the
  walkthrough's table, eight ablations). Declared 0.3.88 (ruling identical-tokens).

### I26 — An imagined game holds nothing its seat can't see
- I26. An imagined game holds nothing its seat can't see (D128, `EngineImagine.cs`; `PlayerSeat.Imagine`, PlayerApi 1.41.0). It is a `GameEngine` of its own with the full rules,
  built by its own constructor. Every card in a library, another hand or face down in exile unseen is made anew from the guess, with a new id; a commander that is
  hidden is where the guess puts it; the random stream is the guess's; the log begins as `PublicLog`, a public extract by event type; the definitions are
  what the seat may know and what the guess hands over, and the real game's database is never asked for a name of the guess, not even to refuse it.
  A new engine field goes in `SandboxFieldTable`, a new event type in `ImaginedLogTable`, a new member that names a definition in `DefinitionMembers`.
  A copy of it (D129, `CopyImagined`) shares only what never changes: a new engine field goes in `CopiedFieldTable` too, and what changes in place is cloned (`ImagineCopyTests`).
  The real game is only read (I24). Pinned by `Test_Inv26_NoHiddenCardsName_IsAnywhereInTheImaginedGame`, `Test_Inv26_TwoGamesTheSeatCantTellApart_GiveTheSameImaginedGame` (two real games the seat can't tell apart, one
  guess, the same answers: the same questions, views, state and log), its five ablations, and `Test_Imagine_WithTheRealCards_GoesAsTheRealGame`.
