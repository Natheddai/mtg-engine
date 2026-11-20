# Walkthrough — slice E (trigger scope: non-self trigger sources)

Rulings 669541a §3 and 9b8ced6. Base: `9c58e97` (engine 0.3.6, corpus re-vendored). **No code until go-ahead.** It touches
pause/resume staging (the mass-destroy remainder and the SBA batch), event shape (`LastKnownInfo`, `GameObject`), and the
trigger queue. CR text quoted from `docs/cr/MagicCompRules_20261106.txt`.

## 1. What exists today (read from code, not assumed)

- **Loader.** `selfScopedTriggerNeedsSelfSource` (constraint, ability scope) requires `trigger.source.self = true` for
  `attacks`, `dealsDamage`, `dies`, `entersBattlefield`, `leavesBattlefield`. Every Perchance watcher stops there. With the
  constraint bypassed (probe, not committed), Brasswhisker Watcher, Gloomcap Sipper/Mourner, Gravebell Listener, Quillwick
  Warden, Rotjaw Swarm, Snarlfang Drummer and Vexhollow Mourner load and pass the smoke run. That run only *loads* them: the
  runtime ignores the source, see below.
- **Runtime.** `TriggerDef` has no source: one event, one effect, a fixed player target. Detection reads only the moving
  object's own abilities (`DetectZoneTriggers`, `DetectTokenEntryTriggers`, the attack and deals-damage scans). For a battlefield
  departure it probes the departed object (its S0 copy inside an SBA batch, D1 INT-3). Nothing scans *other* permanents.
- **Selectors.** `CharView` = (controller, types). `Matches` throws on `subtypes`, `notSubtypes` and `supertypes`. There is no
  token field anywhere: a token is any object created by `TokenCreatedEvent`, with no flag on the object.
- **Simultaneity.** Only the SBA batch (704.3) has an S0. `destroyAll` moves its victims one by one, each move followed at once
  by its trigger detection, so a dying watcher misses later victims and a later watcher misses earlier ones.
  `CreateTokens` appends one `TokenCreatedEvent` per token.
- **LKI.** `LastKnownInfo` holds definition, owner, controller, tapped, damage, P/T, +1/+1 counters, legendary. No types,
  no attachments.

## 2. Rules E implements

- **603.2 / 603.2c.** "An ability triggers only once each time its trigger event occurs. However, it can trigger repeatedly if
  one event contains multiple occurrences." "Whenever a creature dies" triggers once per creature. "Whenever one or more
  creatures die" triggers once per event.
- **603.6a.** "Each time an event puts one or more permanents onto the battlefield, all permanents on the battlefield
  (including the newcomers) are checked." This is a look-forward: the state after the whole event.
- **603.10 / 603.10a.** Look-forward is the default. Leaves-the-battlefield abilities (603.6c: dies, leaves) "look back in
  time", using "the existence of those abilities and the appearance of objects immediately prior to the event".
- **603.3a.** The controller is "the player who controlled its source at the time it triggered". **301.5d:** the Equipment's
  controller, not the equipped creature's.
- **700.4** (dies), **111.1** (tokens), **113.7a** (the ability resolves without its source), **603.4** (intervening if,
  unchanged), **508.3a / 510.3a** (attacks, combat damage: §6).

## 3. Design (E1: enters / dies / leaves watchers)

### 3.1 Data
- `TriggerDef` gains `Selector? Source` (null = the existing self path, byte-identical) and `bool OneOrMore`. The loader fills
  `Source` from `trigger.source` when it is not `{self:true}`.
- `CharView` gains `Subtypes`, `Supertypes` and `IsToken`. `Matches` implements `subtypes`, `notSubtypes`, `supertypes` and
  the new `token` field. I21 is unchanged: the caller builds the view, and the IL scan still pins the file.
- `GameObject.IsToken` (new, serialized only when true): set by `CreateTokens`, and kept across zone moves (a token in a
  graveyard is still a token until 704.5d). **Log change:** `TokenCreatedEvent` payloads gain `"isToken":true`. Games without
  tokens are byte-identical.
- `LastKnownInfo` gains `Types`, `Subtypes`, `IsToken` and `Attachments` (AE ask 5; ids and definition ids of the objects
  whose `HostOf` is this object). All are built from the same view the LKI already uses (S0 inside a group). **Log change:**
  every zone-move event's LKI gains `types`/`subtypes` (both always non-empty for a permanent). **Alternative, ask 3:** keep LKI
  as is and match leaves watchers against S0 in memory. Then only `attachments` is added, serialized only when non-empty.

### 3.2 One event = one group
A **trigger group** is engine memory, like `SbaBatch` (it lives only across its own 616.1 pauses, and `CheckSbaMark`-style
trapping makes it invisible wherever an engine is rebuilt from its log). It holds:
- `S0`: the state immediately before the group's first committed member event. It is captured at that commit, **not at
  propose**, so I18 holds: nothing is computed from S0 that a resume could change. For the SBA batch, S0 is D1's gather state,
  which is unchanged.
- `Members`: the logged member events (moves, token creations), in log order.

Groups: (a) the SBA batch (704.3, existing; combat deaths go through it); (b) one `destroyAll` resolution, including its
`MassDestroyRemainder` resume; (c) one `CreateTokens` call (count tokens, one event, 111.1); (d) any other single move, a
group of one. Groups don't nest. A trigger group opened while another is open is a bug, trapped (InvalidOperation) and tested.

### 3.3 Detection at group end (`DetectWatchers(group)`)
Runs once, after the last member commits, after the self-path triggers that ran per member as today. It never runs in replay:
`TriggerQueuedEvent` is the logged fact (I7).
- **Leaves / dies** (603.10a, look back). Watchers are the permanents on S0's battlefield, **including group members** (T09:
  the dying watcher sees the others). Their abilities come from `EffectiveTriggers(o, S0)`, their controller is
  `DerivedController(o, S0)` (603.3a), and each mover is matched by its logged LKI (`Types`/`Subtypes`/`IsToken`/
  `ControllerIndex`). `relation:"host"` matches when the watcher's id is in the mover's `LastKnownInfo.Attachments`, never
  through `HostOf` on a departed host. "Dies" is FromZone battlefield → NewObject graveyard on the **committed** event, so T11
  (exiled instead) never matches.
- **Enters** (603.6a, look forward). Watchers are the permanents on the battlefield after the group, newcomers included. View
  and controller are taken from that state (T04: the Goblin entrant reads Goblinmask Charm's layer-4 subtype; T40: the copy
  is already applied, since `CopiedEvent` precedes detection in `FinishMoveZone`).
- **Each match:** with `OneOrMore` false, one `QueueTrigger` per (watcher, matching member). With it true, one per watcher if
  at least one member matches. The source is the watcher, the LKI is the watcher's (113.7a, T14), and `triggeringSeq` is the
  first matching member's Seq. Intervening-if (603.4) is unchanged.
- **Self abilities stay on today's path.** `source:{self:true}` never reaches `DetectWatchers`, so no trigger is queued twice.
  A source without `other` includes the watcher itself: "whenever a creature enters" on an entering creature triggers for
  itself (603.6a, "including the newcomers").
- **Order.** Watcher triggers are queued after the members' self triggers. Stack order is still decided at placement (APNAP,
  603.3b, the player's own order), so only trigger ids and queue order differ, and no current card reaches this path.

### 3.4 Loader / manifest / schema
- The constraint narrows to `trigger.on in [attacks, dealsDamage]` (E2 widens it). A table `WatcherEvents`
  (`dies`, `entersBattlefield`, `leavesBattlefield`) becomes manifest key `triggerSourceEvents` (I12).
- **Schema v0.9 (new name, I13)** adds `selector.token` (bool; `false` = nontoken, 111.1) and `trigger.oneOrMore` (bool,
  603.2c). Both are `since 0.9`; a v0.6–0.8 file using them is rejected by version, as in B2. The parked Aura plan called its
  schema v0.9 too; it becomes v0.10, or whichever ships first takes v0.9.
- **"That many"** (Broodcount Spider: the count of matching members as an amount) is not in E1. I'd add it as an amount
  reference when a corpus card needs it.

## 4. Pause/resume (the commit-path part)
- `destroyAll` today: each `MoveZone` can pause on 616.1 and resumes through `MassDestroyRemainder`. The group's `S0` is set
  at the first member's commit (inside the fast path or the resume, whichever commits it), members append on commit, and
  `FinishMassDestroyTail` closes the group and calls `DetectWatchers`. A resume reads live state for the member it commits
  (I18). Only the look-back reads S0, which is fixed history (the D1 INT-3 argument).
- The order of the self-path detection and source retirement inside `FinishMoveZone` is unchanged. Retirement of a member's
  effects still happens after its own move. Watchers look at S0 for leaves, so they don't depend on that order.
- `CreateTokens` (the I19 sink) still never routes through `AppendReplaced`. Opening a group around its loop adds no
  replacement path, so I19 holds without a new termination proof.

## 5. Invariant
**I22 (proposed).** Non-self trigger detection runs once per trigger group, after its last member commits. Leaves watchers
read only the group's S0 and the members' logged LKI. Enters watchers read only the state after the group. Pinned by:
`Test_Inv22_*` (no `HostOf`/live-state read on the leaves arm, IL scan with a decoy), plus three ablations: per-move detection
(T09 fails), live state instead of S0 for leaves (T10 fails), and per-member queueing for `oneOrMore` (T29 triggers twice).

## 6. E2 (proposed split): attacks / combat damage / "enters or attacks"
- **Attacks** (508.3a): one group per declare-attackers. Watchers are live permanents, and `relation:"host"` uses `HostOf` on
  the live attacker ("whenever equipped creature attacks", controller = the Equipment's, 301.5d).
- **Combat damage to a player** (510.2 simultaneous, 510.3a): one group per combat damage step. Needs trigger qualifiers
  `combat` (bool) and `recipient` (selector, `of:"player"`), plus schema (v0.9 if E1 and E2 ship together).
- **"Whenever ~ enters or attacks."** Option A: `trigger.on` accepts an array (one ability, schema). Option B: the compiler
  emits two abilities, with no schema change. They differ only where an effect counts or names "that ability", and no
  current construct does. Ask 2.

## 7. Which of the 40 become loadable (0.3.6 + E1 with v0.9 `token`/`oneOrMore`)
Loadable means every card in the scenario loads. The pool cards for T03 and T29 are re-encoded at v0.9 (they currently drop
"nontoken" / "one or more"; ask 4).

| Loadable (14) | T01, T02, T03, T04, T07, T09, T10, T11, T14, T23, T29, T30, T39, T40 |
|---|---|

| Still blocked (26) | first blocker |
|---|---|
| T05 T06 T08 T21 T31 T37 | Widefield Rebirth/Resurgence, Gravebloom Return: `targetModeNotOnCard` (mass return from graveyard) |
| T12 | Stoneshape Druid: `becomeCreature` unknown |
| T13 T15 T16 | Mindloop Circlet: Aura (parked) |
| T17 | Copperpin Chronicler: `discard` unknown |
| T18 T19 T32 | Bonepit Altar: sacrifice-cost selector (objectScope) |
| T20 | Warhorn Bard: `pump` not legal in a triggered ability; Broodcaller Warden: `createToken` in a triggered ability |
| T22 | Shriveling Mist: `pump` not legal in a spell |
| T24 | Culling Rebirth: two effects in one spell |
| T25 T26 T27 T28 | Copperpin Assembler: Artifact Creature (multi-type); T26/T28 also Shatterglass Spray |
| T33 T36 | Sparkspine Archer: a targeted triggered effect (603.3d), no engine shape |
| T34 | Sweetberry Forager: `optional` ("you may", 603.5) |
| T35 | Twinbolt Shaman: up to two targets |
| T38 | Murkveil Conjuring: `faceDown` |

Without the v0.9 fields, T03 and T29 would load from the current encodings and fail their expected results (Warden triggers on
tokens, Swarm triggers twice). E1 then loads 12. The 14 become real scenario tests (actions plus expected result,
`ValidateState`, replay equality), replacing their `Probe` rejection checks.

## 8. Tests
The 14 scenarios above; I22 and its three ablations; a both-orders test (a watcher's trigger plus a 616.1 choice during
`destroyAll`, both orders); simultaneous newcomers seeing each other (603.6a). No loadable mass-return card exists, so this
needs a loadable two-object entry: two tokens created by one effect, each the copy of a watcher, if copy-tokens load;
otherwise ask 5. Loader rows: watcher shapes, v0.9 fields by version, the narrowed constraint plus an ablation. Fuzz: watcher
cards in the pool, with reach counters `watcher` and `oneOrMore`.

## 9. Asks
1. **Split.** E1 (§3–§5, enters/dies/leaves) then E2 (§6, attacks and combat damage), or one slice?
2. **"Enters or attacks":** `trigger.on` as an array (schema) or two abilities from the compiler?
3. **LKI shape:** characteristics in `LastKnownInfo` (logged, every move event's bytes change) or S0-in-memory matching with
   only `attachments` logged? I'd log them: the second opinion's #10 asks for "detection reads LKI".
4. **Pool re-encode:** may I re-encode Quillwick Warden, Broodcaller Warden, Rotjaw Swarm and Broodcount Spider at v0.9
   (fixture data I wrote in 0.3.4)?
5. **"One event" for `oneOrMore`** is not stated in the CR beyond 603.2c. I've read it as: one SBA batch, one `destroyAll`,
   one `CreateTokens`, one declare-attackers, one combat damage step. This is a rules interpretation, so it needs a sourced
   ruling (e.g. release notes for a "one or more" card) recorded in `INTERPRETATIONS.md` before code.
6. **Token flag:** `GameObject.IsToken`, which changes `TokenCreatedEvent` bytes. The alternative is a definition flag, which
   would be wrong for token copies of nontoken cards (707.2).
