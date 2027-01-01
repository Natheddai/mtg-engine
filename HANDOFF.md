# Engine handoff (State) <!-- budget total=5000 preamble=300 -->

Current state only; budgets: `CONTRIBUTING.md` "State size". Full text of each item: `docs/archive/handoff-archive.md`
(search its `O-n`; the 12-27 block holds the last full list).

## State <!-- budget 1100 -->
- Engine 0.3.98, `PlayerApi` 1.44.0, `dist/` at 0.3.98. Last decision: D134.
- DSL v0.53 is open until the compiler pins it; v0.52 is frozen.
- **Modes are built** (D134), 79 cards; left of their ruling: the five small shapes (46) and a chosen player (98). Next: `REVIEWER_STATUS.md`.
- CI tests in Release with `MtgKeepDebugChecks=true`, so `Debug.Assert` and `#if DEBUG` still run there.
- Random games: next free seeds % 64 == 4 or 6; add a slice's file prefix to `ShapeFilePrefixes`.
- A new engine field goes in `SandboxFieldTable` and `CopiedFieldTable`, an event type in `ImaginedLogTable`, a changing static in `ImagineThreadTests`.
- An effect on a described permanent is a row in `DescribedTargets.cs` (D127), on a group in `DescribedGroups.cs` (D133), in lists in `ComposedEffects.cs` (D132).
- 0.3.90: a new request kind also goes in `LoopAnswers`.
- New sums and products go through `Numbers`. A new mana cost goes in `WayOf`.
- A new field on `GameObject` or loop over permanents: I25 first. A new public kind of choice: `ChoiceOf`.

## Open items <!-- budget 2800 -->
Walkthrough and go-ahead before code:
- **O-9** legend rule choice (704.5j). **O-12** draw doubling. **O-13** chosen-target `instead`.
- **O-14** damage-emitting edge. **O-15** counter-amount modifiers. **O-17** self-entry order after a redirect.
- **O-18** clone `plusCounters` arrive after entry (122.6).
- **O-2** old damage-assignment order (510.1c-d). **O-7** layer 2/4 recheck after 613.8a. **O-34** 704.5h kept until cleanup.
- **O-88** life from lifelink is part of the damage event, so life-gain replacements don't see it (119.10, 120.4c).
Gaps and limits:
- **O-21** search another player's library. **O-27** computed amounts left. **O-28** multi-block and graveyard triggers.
- **O-29** `sacrifice` effects. **O-30** two triggered targets. **O-32** dice. **O-33** shared static condition gate.
- **O-35** 615.12. **O-36** delayed `optional`/`search`. **O-37** hidden id in replacement ids (record only).
- **O-38** 205.1a type set, Kindred, multi-type tokens. **O-43** printed types in attachment conditions.
- **O-45** hybrid Phyrexian. **O-46** revealed cards not in `PlayerView`. **O-47** no entry choices for tokens.
- **O-49** battles. **O-51** replacement staging limits. **O-53** linked return timing (610.3).
- **O-3** legend cleanup residue. **O-4** sets not through `Selectors`. **O-5** unhosted amounts. **O-20** layer 4/6 on lands.
- **O-22** intervening-if recheck (603.4). **O-24** retire name mode (903.3).
- **O-56** to **O-68** and **O-70** to **O-86**: the limits of one built mechanic each (D88 to D119); **O-77** planeswalkers
  (no battles, "−X", emblems), **O-75** shape cards' tokens not in random games, **O-86** prepared. O-84's 508.1d part closed (D123).
- **O-69** closed (D115). **O-89** loops: the limits in D126 (733.3, 733.4, extra combats).
- **O-90** described targets: the limits in D127, and four things the manifest allows and the loader refuses.
- **O-91** play-ahead: the limits in D128 to D130 (not from inside a cast).
- **O-92** stack preview: the limits in D131 (what it doesn't tell; damage from different sources).
- **O-93** composed effects: the limits in D132. **O-94** described groups: the limits in D133.
- **O-95** modes: the limits in D134 (spells only).
