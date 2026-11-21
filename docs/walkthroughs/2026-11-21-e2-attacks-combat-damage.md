# Walkthrough addendum — slice E2 (attacks, combat damage to a player, equipped-creature triggers)

Ruling a079afb ask 1. Base: `8922fb8` (engine 0.3.7, E1 + its T1 fixes). Extends `2026-11-20-e-trigger-scope.md` (§6 there);
the E1 machinery (trigger groups, `DetectWatchers`, `QueueWatcher`, I22) is reused, not restated. **No code until go-ahead.**
It touches the combat-damage pause/resume path (`CombatRemainder`) and the trigger queue. CR text from
`docs/cr/MagicCompRules_20261106.txt`.

## 1. What exists today (read from code)
- **Attacks.** `SubmitDeclareAttackers` logs one `AttackersDeclaredEvent` (all assignments), taps attackers, then queues each
  attacker's own `attacks` triggers (self path, controller = the attacking player). A watcher source on `attacks` is rejected
  (`selfScopedTriggerNeedsSelfSource`, narrowed in E1 to `attacks`/`dealsDamage`).
- **Damage.** `dealsDamage` exists only self-sourced and unqualified: `QueueDealsDamageTriggers` runs once per committed
  `DamageDealtEvent` with amount > 0, combat or not, any recipient. There is no way to say "combat" or "to a player".
- **Combat damage step.** `DealCombatDamage(firstStrikeStep)` emits one `DamageDealtEvent` per assignment (attackers, then
  blockers). Each can pause on 616.1 and resumes through `CombatRemainder`. First-strike and regular steps are two calls.

## 2. Rules
- **508.1m** "Any abilities that trigger on attackers being declared trigger" (one point, after the whole declaration).
  **508.2a** they trigger only at declaration (a creature that later starts matching doesn't). **508.3a** "Whenever [a creature]
  attacks" triggers if it is declared as an attacker, not if put onto the battlefield attacking. **508.3d** "Whenever [a player]
  attacks" triggers if one or more creatures that player controls are declared as attackers.
- **510.2** all combat damage assigned in a step is dealt simultaneously; **510.4** a first-strike step and a regular step are
  two steps (INT-4: two events).
- **301.5d / 603.3a** an Equipment's triggered ability is controlled by the Equipment's controller, not the equipped creature's.
- **603.10** damage and attack triggers are not look-back triggers: the state after the event is used.

## 3. Does the CR settle "declare attackers is one event"? (ruling a079afb ask)
**Mostly, not verbatim.** 508.1m makes every attack trigger trigger at one point, after the whole declaration, and 508.3d's
"if one or more creatures that player controls are declared" reads the declaration as a single occurrence for a "one or more"
condition. Neither says "the declaration is one event" in those words, and I found no rule on "whenever one or more creatures
attack" specifically. My proposal: extend INT-4 at level 1 citing 508.1m + 508.3d, if the reviewer accepts that reading;
otherwise the DECISIONS approximation stays. Either way the engine needs no new grouping code: the declaration is already one
logged event (`AttackersDeclaredEvent`), so the attack group is that event's assignments.

## 4. Design
### 4.1 Attack group
- After the attackers are tapped, `DetectAttackWatchers(assignments)`: watchers are the live battlefield permanents (603.10
  look-forward); each attacker is matched with the live view (derived controller/types/subtypes, token flag; E1 T1). `oneOrMore`
  = once per declaration. The self path stays as is.
- `relation: "host"` ("whenever equipped creature attacks"): the watcher is the Equipment, matched when `HostOf(watcher)` is
  the attacker. The trigger's controller is the watcher's derived controller (301.5d). No LKI is needed: nothing has left.
- Loader: `attacks` joins `WatcherEvents`; `selfScopedTriggerNeedsSelfSource` then covers only `dealsDamage` self-only cases
  (see 4.2) and may be retired. "Whenever [a player] attacks" (508.3d) = `source: {of: "permanent", types: ["Creature"],
  controller: ...}` with `oneOrMore: true`.

### 4.2 Combat damage to a player
- **Schema v0.10** (v0.9 is published, I13): trigger fields `combat` (bool: combat damage only, 510) and `recipient` (selector,
  new position `damageRecipient`, fields `of` ∈ {player} and `controller` ∈ {you, opponent}; `of: "permanent"` stays rejected by
  name until a card needs it). "Whenever equipped creature deals combat damage to a player" = `on: "dealsDamage"`,
  `source: {of: "permanent", relation: "host"}`, `combat: true`, `recipient: {of: "player"}`. The self form keeps
  `source: {self: true}` and may now carry `combat`/`recipient` too (today's unqualified self `dealsDamage` is unchanged).
- **Group = one combat damage step** (INT-4, 510.2/510.4): opened at `DealCombatDamage` start, members are the committed
  combat `DamageDealtEvent`s, closed when the step's damage is done (end of `EmitCombatBlockersFrom`, both the fast path and
  `ContinueCombat`). It survives the step's own 616.1 pauses like the destroyAll group (`CheckSbaMark` trap unchanged).
  Detection at close, before the SBA check (603.10: the source still exists, even if it is about to die).
- **Matching.** Source: the damage source's live view (it is on the battlefield at close; if a replacement removed it, its id
  no longer resolves and the member is skipped: a declared approximation, no card does that today). Recipient: the player, with
  `controller` relative to the watcher's controller. Amount 0 never counts (120.8: a source that would deal 0 damage deals none, and damage triggers don't trigger; today's guard).
  `oneOrMore`: once per step.
- **Self path.** Today a self `dealsDamage` queues per `DamageDealtEvent`. A trampler that damages a blocker and the player in
  one step therefore triggers twice under "whenever ~ deals damage". Whether one source dealing damage to two recipients in one
  event triggers once or twice is a rules question I can't settle from the CR (603.2c covers "multiple occurrences" but not
  whether that is one occurrence per recipient). **Ask 3.** E2 leaves the self path as is unless ruled.

### 4.3 Controller and look-forward reads
All E2 reads are live state at group close (603.10 default), so I22 is unchanged (it pins only the leaves arm). The enters arm
already reads live state; the attack and damage arms are new methods of the same kind, scanned as controls in `Test_Inv22_*`.

## 5. Tests
- Attack watchers: "whenever a creature you control attacks" (per attacker), "whenever one or more creatures you control
  attack" (once), "whenever equipped creature attacks" with the Equipment and the creature controlled by different players
  (gainControl on the creature: the trigger is the Equipment controller's, 301.5d).
- Combat damage: "equipped creature deals combat damage to a player" (unblocked: triggers; blocked, no trample: doesn't;
  trample through: triggers once); first strike + regular attackers with a `oneOrMore` watcher → **two** triggers (510.4,
  INT-4); noncombat damage doesn't trigger a `combat: true` watcher.
- **Both orders:** two damage replacements on the defending player whose order decides whether combat damage is dealt (e.g.
  prevent-all vs. a cross-kind "gain life instead"), with a combat-damage watcher: it triggers only in the order that lets
  damage through; ValidateState + replay each. (616.1 pause inside the combat-damage group.)
- Ablations: per-member detection in the combat-damage group (the `oneOrMore` watcher triggers per creature); one group for
  both damage steps (the first strike + regular test gets one trigger instead of two); `HostOf` replaced by the stored
  attachment controller for the 301.5d test.
- Loader rows: v0.10 fields by version, `damageRecipient` fields, constraints pairing `combat`/`recipient` with `dealsDamage`.
- Fuzz: an Equipment with an attack trigger and one with a combat-damage trigger in the pool; reach `attackWatcher`,
  `damageWatcher`.
- The Perchance file has no attack/damage watcher scenario; acceptance is the tests above.

## 6. Asks
1. **Declare attackers:** extend INT-4 with 508.1m + 508.3d (level 1), or keep the DECISIONS approximation?
2. **Schema v0.10** with `trigger.combat` and `trigger.recipient` (position `damageRecipient`): acceptable for the compiler?
   (The tests that use "0.10" as an unknown future version move to "0.11".)
3. **Self `dealsDamage` with two recipients in one event** (trample): once or twice? Needs a sourced ruling before I touch it.
4. Is `recipient: {of: "permanent"}` ("deals combat damage to a creature") wanted in E2, or left rejected by name?
