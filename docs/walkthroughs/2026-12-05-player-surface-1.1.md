# Walkthrough — player surface 1.1: the combat preview and asks 1, 2, 4 and 5 (ruling 72600a6, step 5)

Status: **design only, no code.** For review before the slice that builds it. Engine 0.3.33 / schema v0.24 / `PlayerApi` 1.0.0.
CR text read from `docs/cr/MagicCompRules_20261106.txt`. Asks quoted from `mtg-reviewer` `notes/engine-asks-player-surface-1.1.md`.

**In plain terms:** a computer player wants to ask "if I attack with these and they block like that, what happens?" and get
the engine's own answer, not a guess. The plan is to answer it by playing the fight out on a private copy of the game in which
every card the asking player can't see has been replaced by a blank card, nobody casts anything, and every choice a player
would make is filled in by a stated default and listed in the answer. The real game, its log and its random numbers are never
touched. The same copy answers "which of my creatures could block which attacker". Four smaller additions tell a program which
abilities make mana, how many targets a spell or ability asks for, which lands always enter tapped, and what each activated
ability does.

Verified = read in the code or the CR at `origin/main` 91fe4d6 (code tree of 3046746); Measured = run in this session (numbers
below); Suspected = expected, not yet run.

## 0. Where it lives, and what does not change

| Item | Members (all additive) | Where |
|---|---|---|
| Ask 1 | `AvailableAction.IsManaAbility` | `Decisions.cs` (record), set where the offers are built |
| Ask 2 | `AvailableAction.TargetsRequired`; `CardFactsView.TargetsRequired`, `AdventureTargetsRequired` | same; `PlayerApi.cs` |
| Ask 3 | `PlayerSeat.PreviewCombat`, `PlayerSeat.PreviewBlocks`; runner twins on `GameEngine`; records in §3.7 | new `EnginePreview.cs` (a `GameEngine` partial) |
| Ask 4 | `CardFactsView.EntersTapped` | `PlayerApi.cs` |
| Ask 5 | `CardFactsView.Abilities`, `CardFactsView.KeywordAbilities`, `PermanentView.KeywordAbilities` | `PlayerApi.cs`; the loader keeps a keyword marker on triggered expansions |

**Log, fuzz digest, capabilities: none of the three change (Suspected; checked in the build).** No event type, event field or
logged request changes. The new `AvailableAction` fields are `[JsonIgnore]` (like `Payable`, `Affordable`, `ManaPlan`), so a
logged `PriorityActionRequest` keeps its bytes and a request read back from a log carries the defaults (`false`, `0`). The
preview's own events live in a throwaway log (§3.2) and are never appended to the game's log. `capabilities.json` is generated
from `DslVocabulary` (I12) and no vocabulary table changes. Ask 5's loader marker sits on `TriggerDef`, which is never logged.
`PlayerApi` 1.0.0 → **1.1.0** (minor: members added, none changed; `PLAYER_API.md` §1 and §9). Engine version: the build cuts
0.3.34.

**Split (ruling: "say whether ask 5 rides in the same cut").** Recommendation: **1.1.0 = asks 1, 2, 3, 4** (one build slice,
the combat preview first in the commit order); **1.2.0 = ask 5** as its own small slice right after. Ask 5 touches the loader
(the keyword marker on triggered abilities) and a generated description table, which is a different review from the preview's
commit-path one, and it is not on milestone 2's critical path (the ruling and the asks note agree). If the reviewer prefers one
cut, ask 5 adds about one commit; nothing in §3 depends on it.

## 1. Ask 1 — mana abilities on `AvailableAction` (605.1a)

**Shape.** `[JsonIgnore] public bool IsManaAbility { get; init; }` on `AvailableAction`: true for every `ActivateManaAbility`
(a land's intrinsic ability, 305.6, which the engine already treats as a mana ability) and for every `ActivateAbility` whose
`ActivatedDef.IsManaAbility` is true; false for every other action. Set at the one place the offers are built (the same pass
that sets `Payable`/`Affordable`), read from the ability itself through `TryAbility` (`EngineAffordable.cs:93` already does).
Never a restated list.

**The engine's own test (Verified, `Dsl.cs:1219-1221`).** `isMana = effects.Any(AddMana) && effects.All(TargetsRequired == 0)
&& !libraryMove`, where `libraryMove = effects.Any(DrawCards)`. Against the four 605.1a conditions:
1. *No target (115.6):* covered (`TargetsRequired == 0` on every effect).
2. *Could add mana:* covered (`AddMana` present).
3. *Not a loyalty ability (606):* holds vacuously: `AbilityCosts` (`Cards.cs:87-95`) has no loyalty cost, so no loyalty ability
   can be written today. When one is added, the cost kind must feed this test.
4. *Cost and effect move no card to or from a library:* **only draw is checked.** Costs: no cost kind moves a library card
   (`mana`, `tap`, `untap`, `sacrifice`, `discard`, `payLife`, `removeCounters`), so the cost half holds. Effects: `Search`
   (701.23, a card leaves the library, `Dsl.cs:1073`) is **not** checked. An activated ability `[addMana, search]` would be
   marked a mana ability; the comment at `Dsl.cs:1073` says "never a mana ability", but the code does not enforce it.
   **Finding F1 (Verified by reading; reachability Suspected):** whether a card file can combine the two in one ability is
   pinned by a test in the build. Fix, general form: a table `DslVocabulary.EffectMovesLibraryCard` that classifies every
   `CardEffect` (today true for `DrawCards` and `Search`; `MoveZoneTo` is targeted, so condition 1 already excludes it), read by
   the loader, with a test that fails when a new `CardEffect` is unclassified.

**Tests.** `Test_PS11_IsManaAbility_EqualsTheEnginesOwnTest` (four-deck games, every offered action: the field equals
`ActivatedDef.IsManaAbility`, or true for `ActivateManaAbility`); Sol Ring true, an equip false, Commander's Sphere's two
abilities true and false; `Test_PS11_605_1a_SearchIsALibraryMove` (F1: `[addMana, search]` is not a mana ability; ablation: the
table without `Search` fails it). `ValidateState` and replay equality on each game.

## 2. Ask 2 — how many targets (601.2c, 115.1, 115.6)

**Shape.** `[JsonIgnore] public int TargetsRequired { get; init; }` on `AvailableAction`: for `CastSpell` the definition's
`TargetsRequired` (`Cards.cs:301`, read at `Engine.cs:1765/1785`); for `CastAdventure` the Adventure definition's; for
`ActivateAbility` `ActivatedDef.TargetsRequired` (its `Primary`, `Cards.cs:145-146`); 0 for everything else.
`CardFactsView` gains `TargetsRequired` (the printed card's spell) and `AdventureTargetsRequired` (0 when there is no
Adventure). Each number is exactly what the following `TargetSelectionRequest` / `AbilityTargetsRequest` asks for.

**Can the count depend on a choice made while casting? (Verified: no, today.)** The vocabulary has no modes on spells (the
loader's `mode` key is a replacement's `double`, `Dsl.cs:2008`), no kicker or other additional cost that adds targets, and no
"up to N" (115.6's zero-target case): a spell or ability needs exactly `TargetsRequired` targets, 0 or 1. A copy's "choose new
targets" (707.10b) happens at resolution, not casting. Triggered abilities' targets (603.3d, D60) are chosen at placement and
are not actions. `PLAYER_API.md` will say: "the exact number; when a future card makes it depend on a choice during casting,
this becomes the largest possible number and the member says so" (a 1.x note, no shape change).

**Tests.** `Test_PS11_TargetsRequired_MatchesTheNextRequest` (four-deck games: for every action taken that is a cast or an
activation, the count equals the number of targets the next request asks; a targeted burn spell 1, a draw spell 0, an equip 1);
ablation: report the printed card's count for an Adventure cast (Bofur, Reliable Guardian: Concerted Care targets one
permanent, the creature spell none) and the test fails.

## 3. Ask 3 — the combat preview

### 3.1 The question and the answer
```csharp
public CombatPreview PreviewCombat(CombatProposal proposal);            // on PlayerSeat; GameEngine.PreviewCombatFor(seat, proposal) for the runner
public BlocksPreview PreviewBlocks(int attackingSeat, ImmutableArray<AttackAssignment> attacks);
public sealed record CombatProposal(int AttackingSeat, ImmutableArray<AttackAssignment> Attacks,
    ImmutableArray<BlockAssignment> Blocks, ImmutableArray<BlockerOrderProposal> Orders);   // Orders may be empty
public sealed record BlockerOrderProposal(int AttackerId, ImmutableArray<int> OrderedBlockerIds);
```
`AttackAssignment` and `BlockAssignment` are the existing response records (`Decisions.cs:232-234`), so a bot proposes a
combat with the same values it would submit. Both questions are read-only: they return a new immutable record, store nothing,
and log nothing.

### 3.2 No effect on the real game (I2, I8)
The preview never runs on the real engine. It builds a **sandbox engine** with a private constructor
(`GameEngine(GameEngine real, int seat)`), not `MemberwiseClone`: `TestFork` (`PlayerApi.cs:196`) shares engine-memory
objects, and one of them is a mutable class (`PendingReplacementSlot`, `ReplacementOrder.cs:147`, `SetRemainder`), so a clone
that paused would write into the real engine's staging. The sandbox gets:
- **State:** `Redact(real.State, seat)` (§3.3), a new immutable value. `GameState` is a record and every applier folds with `with`
  (I2), so nothing the sandbox commits can reach the real state.
- **Log:** a list that reads the real log as a frozen, read-only prefix (never copied, never written) plus its own suffix. Only
  two engine methods read `_log` (Verified: `QueueBatchEntryTriggers`, `Engine.cs:716`; `LastKnownFromLog`, `Engine.cs:1450`);
  in the sandbox both are limited (§3.3). A new IL test lists every `_log` reader, so a third one must be reviewed for the
  sandbox before it can exist.
- **Engine memory:** fresh (`_seq` and `_nextRequestId` start from the real values, every staging field null). The preview is
  refused (a `Rejection`, I15) while the real engine is mid-step: when `Paused()` (`Engine.cs:302`), or a cast, copy choice or
  trigger-target staging is open. It is available whenever the real pending request is a `PriorityActionRequest`,
  `DeclareAttackersRequest` or `DeclareBlockersRequest`, which is when a bot decides combat.
- **Random numbers:** the game's generator lives in state (`GameState.Rng`, I1), so the sandbox cannot advance the real one. It
  also must not *use* it: a sandbox that rolled with the real stream would show the asking seat the real game's next roll or
  shuffle. `Redact` replaces `Rng` with a fixed constant (`RngState.FromSeed(0)`). Any roll, coin flip or shuffle the sandbox
  still makes (a dice trigger, a shuffle after a search, §3.4) is listed in the answer's `Flags` as `Random`, and the outcome
  is labelled "one possible result".

**Proof by test** (`Test_PS11_Preview_RealGameUntouched`): over the four-deck games, at every point a preview is allowed, take
`State`, `Log.Count`, the log's JSON digest, `Pending` and `State.Rng` before and after 1-3 previews; all equal. Then the game
continues and its whole log digest equals the same seed's digest with no previews (so the fuzz digest is unchanged by previews).
Ablation: run the sandbox on the real engine (a test seam) and the test fails.

### 3.3 Hidden information (D64)
The answer must depend only on what the asking seat may see (`VisibleTo`, `PlayerApi.cs:229`: public zones and its own hand).
Two layers, the first structural:
1. **Redaction.** In the sandbox state, every object the seat may not see (every library, including its own, whose order it
   does not know; other seats' hands) becomes a placeholder: same id, owner and zone, `DefinitionId` = a built-in
   `__hidden` definition (no types, no abilities, no cost; added to a sandbox-only `CardDatabase` that is the real one plus that
   definition, built once per engine), every other field default. Zone sizes stay the same (hand and library sizes are
   public, 402.3 and 401.2). The two log readers answer only for public facts: `LastKnownFromLog` returns null for a move whose
   `FromZone` was hidden, and `QueueBatchEntryTriggers` looks only at the sandbox's own suffix. So the sandbox's input is a
   function of the seat's view plus its own hand, and so is everything it computes, its answer included.
2. **Leaving out what would look.** A triggered ability whose effect reads or moves a hidden card, or uses randomness, is
   dropped as it would be put on the stack (`PlaceOneTrigger`, `Engine.cs:2006`, the existing `TriggerDroppedEvent` path, in
   the sandbox only) and named in `Flags` (`LeftOutHidden` or `Random`, with the trigger's name and source). Which effects
   those are is one table, `DslVocabulary.EffectReadsHiddenOrRandom` (today `DrawCards`, `Search`, `RollDice`), with a test that
   fails when a `CardEffect` is unclassified. Triggered abilities carry one effect (D61), so dropping a trigger drops nothing
   else. Anything else that still touches a hidden zone in the sandbox (a replacement that draws instead, 614; a draw step on
   the way to another seat's turn, §3.5) runs on placeholders and is flagged `HiddenZoneTouched`.

**Test** (`Test_PS11_Preview_NonInterference`, as `Test_PS_NonInterference_ViewsRoutingProbesAndFacts`): at sampled points of
the four-deck games, permute every card the asking seat may not see (other hands, all libraries) and compare the preview's
JSON for several proposals (own attacks, another seat attacking the asker): byte-equal. Ablations: (a) no redaction, with a
test card "whenever this attacks, search your library for a creature card and put it onto the battlefield" and the drop
disabled, so the real library decides: the answers differ; (b) the drop disabled with redaction on: the answer no longer names
the trigger in `Flags` and the test that expects the flag fails.

### 3.4 The rules it runs: the engine's own, from declared attackers on
The sandbox does not compute combat; it plays it through the engine's real code and reads the sandbox log. Nobody casts a
spell or activates an ability: every priority request in the sandbox is answered with a pass (stated in the answer as an
assumption). The run:
1. **Attackers** are submitted through `SubmitDeclareAttackers` (`Engine.cs:2222`): its validation (`ValidateAttacker`,
   2109: 508.1a, defender, haste and 302.6, `cant_attack`), the 508.1f taps (vigilance excepted), and attack triggers (508.2a)
   and watchers. An illegal attack returns `Legal = false` with the engine's own reason (I15).
2. **Attack triggers resolve** with everyone passing (APNAP order, 603.3b; a `TriggerOrderRequest` takes the listed order).
3. **Blockers** for each defending seat are submitted through `SubmitDeclareBlockers` (2299): `ValidateBlock` (509.1a untapped,
   509.1b `cant_block`, flying/reach 702.9b/702.17b), menace (702.111b) and `DetectBlockTriggers` (`EngineWatchers.cs:323`,
   509.3a/c). A defending seat the proposal gives no blocks declares none (named in `Choices`).
4. **"Blocks / becomes blocked" triggers resolve with no player responding**: bushido (702.45a, "+N/+N until end of turn"; its
   expansion is a triggered pump on its source, `Dsl.cs:119`) and any other such trigger, through the real stack.
5. **Damage assignment.** The engine today models the pre-Foundations order (`OrderBlockersRequest`, `SubmitOrderBlockers`
   2358; open item **O-2**): the attacking player orders a multiply-blocked attacker's blockers, and `EmitCombatAttackers`
   (2471) assigns lethal (`LethalNeeded`, 2391, deathtouch 702.2c) to each in order, the rest to the last blocker without
   trample (510.1c) or to the player with trample (702.19b). **The caller supplies the order** (`Orders`); without one, the
   default is the order the proposal lists those blocks in, named in `Choices`. Why the caller: the division is the
   attacking player's choice (510.1c), the bot is the one making it, and a default the bot cannot change would hide the choice
   it is trying to judge. When O-2 replaces the order with a free division (current 510.1c-d: "divided as its controller
   chooses among them"), `BlockerOrderProposal` gains a per-blocker amount with the same default rule (a 1.x minor).
6. **First strike and double strike** (510.4, 702.4b, 702.7b): the engine's two damage steps (`ShouldSkipFirstStrike` 2568,
   `DealsThisStep`). State-based actions run after each damage step (704.3, `RunSbaOnce` 3070), so a creature killed by first
   strike damage deals no regular damage.
7. **Prevention and replacement** (615, 616): every damage event goes through `EmitDamagePausable` (818) and `AppendReplaced`
   (213), the only commit paths (I6), with Frodo-style shields and prevention as the game would apply them. When two or more
   apply, the engine asks the affected player (616.1, `ReplacementOrderRequest`). **The preview's default: the candidates in the
   order the request lists them** (the engine's canonical order), and the answer names the player, the event and the order
   taken in `Choices` with rule `616.1`. A caller cannot change it in 1.1.0 (a 1.x minor can add it if a bot needs it).
8. **Deathtouch and lifelink** (702.2b, 702.15b): read from the dealing source as the engine deals the damage (`Engine.cs:838`).
   (Finding 2 of ruling 72600a6, a gone noncreature source, does not reach combat damage: its sources are creatures.)
9. **Removed from combat** (506.4): the engine's own `RemovedFromCombatEvent` (a creature that leaves the battlefield or changes
   controller); the answer marks such a creature.
10. **State-based actions after each step** (704): deaths (704.5f/g/h), the legend rule (704.5j, the engine's existing
    approximation, O-9), and player losses (704.5a, 704.6c). A commander that would die asks its owner about the command zone
    (903.9b/704.6d); the default is "yes", named.
11. The run stops when the sandbox reaches the end of combat step, the game ends, or the budget (§3.8) is spent.

**Every choice the preview makes for a player is in `Choices`** (seat, rule, what was chosen): no-block for a seat not given
blocks, blocker order, trigger order, a trigger's target (default: the first option the engine lists), "you may" (default: yes,
603.5), 616.1 order, 903.9b. Every assumption is in `Flags`: `NoOtherActions`, `LeftOutHidden`, `Random`,
`HiddenZoneTouched`, `TurnsAdvanced` (§3.5), `Budget`.

### 3.5 Any seat's combat (3b)
`AttackingSeat` may be any live seat. The sandbox gets there with the engine's own turn structure, never by editing state:
from the real moment it answers every request as in §3.4 (pass; no attackers in any other seat's declare attackers step; the
defaults above for cleanup discards, 514.1, which takes the first cards listed) until `AttackingSeat`'s next
`DeclareAttackersRequest`. On the way the engine itself untaps that seat's permanents (502.3), ends summoning sickness through
its turn marks (302.6, `IsSummoningSick`, `EngineActivated.cs:116`), removes damage and ends "until end of turn" effects in
cleanup (514.2), and runs upkeep and end-step triggers (those that would look at hidden cards are left out, §3.3). Draw steps
draw placeholders (flagged `HiddenZoneTouched`). The answer says how many turns were advanced (`TurnsAdvanced`) and lists
anything that happened before combat (deaths, life changes) separately from combat. If the attacking seat is the active player
and the declare attackers request is pending or ahead this turn, no turn passes. If attackers are already declared this
combat (the real pending request is a `DeclareBlockersRequest`), the sandbox starts there and `Attacks` must equal the declared
attacks (else a rejection naming the difference). The other seat's hand is never considered: it is placeholders (§3.3).

### 3.6 Legal blockers per attacker (3b)
`PreviewBlocks(attackingSeat, attacks)` runs the same sandbox through steps 1-2 of §3.4 and reads, for each defending seat,
the `DeclareBlockersRequest` the engine itself would ask (`StepDeclareBlockers` 2274, `LegalBlockers` 2142): for each attacker,
the defending seat's untapped creatures that could block it (509.1a-b, 702.9b, 702.17b), and `MinimumBlockers` = 2 for menace
(702.111b, "needs two or more"), else 1. Because attack triggers have resolved first, an attack trigger that grants flying
counts. Today the flying check is written three times (`LegalBlockers`, `CanFixMenace` 2168, `ValidateBlock` 2185); the build
folds them into one `CanBlock(blocker, attacker)` predicate and one `MinimumBlockers(attacker)` used by those three, the menace
check in `SubmitDeclareBlockers` and the preview (one source, like `LegalEquipHost`).

### 3.7 The answer
```csharp
public sealed record CombatPreview(bool Legal, string? Rejection, int TurnsAdvanced,
    ImmutableArray<CreatureOutcome> Creatures, ImmutableArray<PlayerOutcome> Players,
    ImmutableArray<PreviewChoice> Choices, ImmutableArray<PreviewFlag> Flags, bool Complete);
public sealed record CreatureOutcome(int ObjectId, string DefinitionId, int Controller,
    int? PowerWhenDamageBegins, int? ToughnessWhenDamageBegins,        // after bushido and other triggers, 510.1a
    ImmutableArray<DamageLine> Dealt, ImmutableArray<DamageLine> Taken,
    bool Dies, string? LeftBattlefieldTo, bool RemovedFromCombat, bool ChangedBeforeCombat);
public sealed record DamageLine(int Step, int SourceId, Target Recipient, int Amount);   // Step 1 = first-strike step, 2 = regular; Amount actually dealt (after 615/616)
public sealed record PlayerOutcome(int Seat, int LifeBefore, int LifeAfter, int CombatDamageTaken, int LifeGained,
    ImmutableArray<CommanderDamageView> CommanderDamageAfter, int PoisonAfter, bool WouldLose, string? LoseReason, bool LostBeforeCombat);
public sealed record PreviewChoice(int Seat, string Rule, string What);
public sealed record PreviewFlag(string Kind, string What);
public sealed record BlocksPreview(bool Legal, string? Rejection, ImmutableArray<AttackerBlockOptions> Attackers, ImmutableArray<PreviewFlag> Flags);
public sealed record AttackerBlockOptions(int AttackerId, int DefenderSeat, ImmutableArray<int> CanBeBlockedBy, int MinimumBlockers);
```
Every value is read from the sandbox: `DamageDealtEvent`s (amount dealt, combat flag), `ObjectMovedZoneEvent`s, the derived
power and toughness as the first damage step begins, the sandbox's final `PlayerState` (life, `CommanderDamage`,
`PoisonCounters`). **Who would lose** (3b) is the engine's own state-based actions in the sandbox, `PlayerLostEvent` and its
reason: life 0 or less (704.5a), 21 combat damage from one commander (704.6c, 903.10a). Ten poison (704.5c) is **not checked
by the engine today** (`RunSbaOnce` has no 704.5c line, Verified; and nothing gives poison counters yet: `PoisonCounters` has no
producer, `State.cs:61`, and `addCounters` kind `poison` is not implemented, `DslV06Tables.cs:309`), so no game is wrong now.
**Finding F2:** the day poison can be given, 704.5c must land in `RunSbaOnce` in the same slice; the preview then reports it
with no change. A rejection that would name an object the seat may not see is the generic message (D64).

### 3.8 Cost and bound
**Measured** (scratch harness, not committed: the four-deck games, seeds 0-9, Release build, this container; at each declare
attackers request with legal attackers, fork the engine, attack with every legal attacker, pass every priority and answer
other requests at random until the end of combat; 184 timed runs): **median 6.3 ms, 95th percentile 37 ms, slowest 102 ms**;
battlefield median 46 and at most 59 permanents, 400 objects; at most 27 decisions per run. Copying and redacting the state:
0.17 ms; the fork itself: 0.02 ms. **About nine-tenths of the time is the priority passes**: each pass builds the next
`PriorityActionRequest` with its offers and their `Payable`/`Affordable`/`ManaPlan`, which the sandbox never reads.
- **Plan:** in the sandbox, a priority request is built without offers (a sandbox flag read where the offers are built); a
  pass needs none. Expected (Suspected) about 1 ms per own-turn preview; the build measures again on the same harness, as a
  test that prints the numbers (not timed in CI: I1 forbids a clock in the engine, and a timed CI test would be flaky) and
  states them in its report.
- **Bound:** a sandbox stops after 2,000 decisions or 20,000 events or when it has advanced `PlayerCount` turns, and returns
  `Complete = false` with a `Budget` flag; no unbounded loop is possible. At 128 previews per decision (bot v1's cap), the
  measured median today is 0.8 s per decision and the 95th percentile about 4.7 s; with the planned cut, Suspected about
  0.15 s. A next-turn preview (§3.5) costs more (one or more turns of passing); the build measures it separately.

### 3.9 Generality
Nothing in §3 names a card or a keyword beyond what the engine already reads: the sandbox runs whatever combat rules the engine
has, so a new keyword or trigger is previewed the day the engine supports it. Special cases and their general forms: the
damage order (O-2: a free division, §3.4 step 5); 616.1 and other player choices are defaults (general form: caller-supplied
answers, a later minor); hidden-zone effects are left out (general form: none needed, the redaction already makes the answer
independent of hidden cards; leaving out keeps it honest); 704.5c (F2).

## 4. Ask 4 — enters tapped (614.1c-d)
`CardFactsView.EntersTapped`: true when the card always enters tapped: its card-level `entersTapped` flag (`Cards.cs:298`, read
at `Dsl.cs:868`; the engine lowers it to an `enterTapped` replacement, `Effects.cs:966`), **or** a self `entersBattlefield`
replacement with `instead` `enterTapped` and no `unless` and no `while` condition (the C1 shape, `Dsl.cs:288-299`; 614.1c-d).
False for conditional ones (a check land's "unless you control a Mountain or a Plains", `unless`), documented in
`PLAYER_API.md`: whether they apply is decided by the engine when the land enters. **The replacement form is the one that
matters (Verified in the vendored decks):** the compiler writes The Autonomous Furnace and The Hunter Maze as a self
`entersBattlefield` replacement `enterTapped` with no condition, and Clifftop Retreat and Cinder Glade the same with `unless`;
none of the four uses the card-level flag. **Test:** `Test_PS11_EntersTapped`: The Autonomous Furnace and The Hunter Maze true,
Clifftop Retreat and Cinder Glade false, a basic false, a card with the card-level flag true; ablation: read only the card-level
flag and The Autonomous Furnace fails.

## 5. Ask 5 — what an activated ability does, and keywords with their numbers (1.2.0 unless the reviewer folds it in)
**Shape.** `CardFactsView.Abilities`: one `AbilityFactsView(int Index, AbilityCostView Cost, string Timing, bool IsManaAbility,
int TargetsRequired, string? Keyword, ImmutableArray<EffectFactsView> Effects)` per activated ability in `CardDefinition.Activated`
order, so `AvailableAction.AbilityIndex` indexes it (no copy on the action). `AbilityCostView` mirrors `AbilityCosts`
(`Cards.cs:87-95`) field for field. `EffectFactsView(string Kind, int Amount, string Target, string? Detail)`: `Kind` is the
DSL node name (`addMana`, `search`, `draw`, `pump`, `attach`, `sacrifice`, ...) from **one generated table** that maps each
`CardEffect` to the node the loader read it from (the reverse of the loader's tables; a test checks that every `CardEffect` has
a name and that each name is an effect node in the manifest, I12), never hand-written prose. `KeywordAbilities`:
`KeywordView(string Name, int? N, ManaCost? Cost)` on `CardFactsView` and (derived) on `PermanentView`: every keyword in
`Keywords`, plus every ability that is a keyword's expansion. **Bushido today appears nowhere** (Verified: the expansion
replaces the keyword ability, `DslV06.cs:740-748`, and the triggered branch does not keep `expandedFrom`; only activated
abilities keep it, `Dsl.cs:1209`), so the loader keeps the keyword name and `n` on `TriggerDef` (not logged). Konda, Lord of
Eiganjo then lists `bushido 5`, Devoted Retainer `bushido 1`; equip lists its cost; ward its cost. `Keywords` (1.0.0, names)
also gains the name `bushido` so the plain list is complete; the structured list carries the number. Two instances list twice
(702.45b). **Tests:** generated-table completeness; Konda, Devoted Retainer, Samurai Enforcers, Sol Ring, Commander's Sphere,
Arid Mesa, an equip; ablation: drop the trigger marker and the bushido cases fail.

## 6. The build's test list (every game test runs `FuzzTests.ValidateState` and replay-from-log equality)
| Test | Pins | Ablation (shown failing) |
|---|---|---|
| `Test_PS11_Preview_RealGameUntouched` | §3.2: state, log, digest, pending, RNG equal before and after | sandbox on the real engine |
| `Test_PS11_Preview_NonInterference` | §3.3 | (a) no redaction + no drop; (b) no drop |
| `Test_PS11_Preview_Konda` | Konda (3/3, indestructible, bushido 5) blocked by a 6/6: Konda 8/8 when damage begins, deals 8, the 6/6 dies, Konda survives | bushido trigger not resolved in the sandbox |
| `Test_PS11_Preview_DevotedRetainer` | Devoted Retainer (1/1, bushido 1) blocks a 2/2: both 2/2, both die | same |
| `Test_PS11_Preview_FirstStrike` | a 2/2 first striker blocked by a 3/2: the 3/2 dies in step 1 and deals no damage | first-strike step skipped (`ShouldSkipFirstStrike` forced) |
| `Test_PS11_Preview_DoubleStrikeTrampleDeathtouchLifelink` | 702.4b, 702.19b, 702.2b/c, 702.15b each against the real game's result | — |
| `Test_PS11_Preview_CommanderDamage` | a commander that has dealt 18 attacks with 3 power: the defender `WouldLose`, 704.6c | read commander damage before the step |
| `Test_PS11_Preview_616_1_Default_BothOrders` | two prevention/replacement effects on one damage event: the default is the first listed; the preview equals the real game answered first-listed; the other order answered in the real game gives the other result (616.1 both orders) | default takes the last listed |
| `Test_PS11_Preview_RemovedFromCombat_And_Sba` | 506.4 and 704 after each step | — |
| `Test_PS11_Preview_AnySeat` | another seat attacking the asker next turn: untap, sickness, cleanup by the engine; `TurnsAdvanced` | — |
| `Test_PS11_Preview_RejectsMidStep_And_Illegal` | I15 rejections; generic message for a hidden id | — |
| `Test_PS11_Preview_MatchesTheGame` | at sampled declare-blockers points of the four-deck games: preview, then play the same blocks with all passing on a fork; equal outcomes | — |
| `Test_PS11_PreviewBlocks` | 509.1a-b, flying/reach, menace `MinimumBlockers` 2; equals the engine's `DeclareBlockersRequest` | flying check removed from `CanBlock` |
| `Test_PS11_LogReaders_Listed` | IL: the only `_log` readers are the known ones | decoy reader |
| `Test_PS11_Preview_Cost` (prints, never asserts time) | §3.8 | — |
| asks 1, 2, 4 (5) | §1, §2, §4 (§5) | as listed there |

## 7. Invariants touched
I1 (no clock in the engine: the cost test lives in the tests project), I2 (a new state value), I6/I16 (the sandbox uses the two
commit paths unchanged), I8 (the sandbox logs its own decisions in its own log), I10/I11/I21/I23 (read through the existing
derived views). Proposed **I24 — A preview never changes the game** (the real state, log, sequence, pending request and random
number generator are the same before and after any preview, and its answer depends only on what the asking seat may see),
pinned by the first two tests in §6 and an IL check that `EnginePreview` writes no field of the real engine. **D66** records the
sandbox design. No change to `AppendReplaced`, `ReplacementEngine`, layers or copy effects.

## 8. Findings
- **F1** (§1): 605.1a's library clause checks draw only; an `[addMana, search]` ability would be a mana ability. Verified by
  reading; reachability Suspected. Fixed in the build.
- **F2** (§3.7): 704.5c is not in `RunSbaOnce`; unreachable today (no poison producer). Record as an open item.
- **F3** (§3.6): the flying block check is written three times; folded into one predicate in the build.
- O-2 (pre-Foundations damage order) bounds the preview's division input (§3.4 step 5); no new item.
