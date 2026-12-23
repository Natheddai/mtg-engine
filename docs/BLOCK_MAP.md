# Block map: the reviewer's universal build order vs the engine's vocabulary

J item 7 (rulings d311b70, a47c668). For each block name in the reviewer's `notes/universal-build-order.md` (mtg-reviewer),
the engine's own vocabulary at engine 0.3.38 / Card DSL v0.27, read from `contract/capabilities.json` and the open items in
`HANDOFF.md`. Built **from the block names only**, never from any Forge file. **supported** = the block's ordinary form loads
and runs; **partial** = some forms; **missing** = no vocabulary yet. Like the note's counts, "supported" is an upper bound:
amounts are fixed numbers or (0.3.25, v0.18) computed amounts in effect slots — `count`, `greatest`, `total`, `statOf`
source/target, read when the effect is applied (X in a mana cost, die results and `triggerObject` aren't implemented, O-27) —
and selectors are the v0.6 selector at the positions the manifest lists. Updated in every slice that changes the vocabulary
(ruling 684f7ce). Not a block of its own: (0.3.29) "you may" and "if you do" are effect flags (`optional`, `ifYouDid`) in
triggered and activated abilities (`ifYouDid`: activated only), not in spells yet.

| # | Block | Status | Engine vocabulary (or what's missing) |
|---:|---|---|---|
| 1 | `effect:Pump` | supported | effect `pump` (±N/±N or a computed amount, until end of turn or indefinite), `grantKeyword`; targeted, or the ability's own source (activated; triggered since 0.3.26) |
| 2 | `static:Continuous` | partial | statics `modifyPT`, `setPT`, `definePT`, `grantKeyword`, `removeKeyword`, `changeTypes`, `changeColors`, `setController`, `removeAllAbilities`; affected sets are creature teams, the equipped creature and (0.3.36) the source itself; (0.3.36) `grantAbility` (an activated or triggered ability, layer 6), `while` conditions `host`, `turn` and `controls` a selector, statics that work from the graveyard (`zone`). Missing: land-wide statics (O-20), the enchanted creature (O-10); (0.3.55) groups by `anyTypes`, `token`, `attachedBy`; `while` `enduringStory`; rule statics `castAsThoughFlash`, `extraTrigger` |
| 3 | `effect:DealDamage` | supported | effect `damage` to a target (any, creature, player, opponent) or a fixed player set; fixed or computed amount; (0.3.37) triggered: "that player" (`triggerPlayer`), a chosen target of any controller, "that much" (`eventAmount`), dealt by the trigger object (`source`); (0.3.38) triggered `targetCreature` / `targetAny` (115.4), damage to each [selector] in any ability (`eachTarget`) |
| 4 | `effect:Mana` | supported | `addMana` (one colour, or one of `orColors`), `addManaIdentity` (INT-7), intrinsic land mana (305.6); (0.3.38) spend restrictions and riders (106.6), "any colour that [selector] could produce" (106.7), fixed combinations, hybrid costs (107.4e), `activateIf` on mana abilities |
| 5 | `effect:Destroy` | supported | effect `destroy` (target); (0.3.38) a creature chosen at random among a [selector] (`randomTarget`) |
| 6 | `effect:Token` | partial | `createToken`: generated creature/artifact tokens (P/T, types, colours, keywords, their own abilities since 0.3.27), predefined Treasure, living weapon's Germ; from spells and (0.3.27) triggered abilities. Missing: token supertypes such as legendary (O-3), from activated abilities; (0.3.55) artifact tokens with abilities (Equipment) |
| 7 | `trigger:ChangesZone` | supported | `entersBattlefield`, `dies`, `leavesBattlefield`; self and watcher sources, "one or more" (I22); "enters or attacks" and other lists (`orOn`, 0.3.26) |
| 8 | `effect:Draw` | supported | effect `draw` |
| 9 | `keyword:Flying` | supported | keyword `flying` |
| 10 | `effect:PutCounter` | partial | `addCounters` with `p1p1` (spells, activated; 0.3.37 triggered: itself, the trigger object, the equipped creature, a group, a chosen target of any controller) and (0.3.37) `hone` (122.1j, triggered only); `poison` defined, not implemented |
| 11 | `effect:GainLife` | supported | effect `gainLife` |
| 12 | `keyword:Enchant` | missing | Auras deferred (O-10; walkthrough reviewed); the `enchant` expansion is empty |
| 13 | `trigger:Phase` | partial | `upkeep`, `endStep`, `firstMainPhase`, scopes each/self/you. Missing: other steps and phases |
| 14 | `effect:Discard` | missing | discard exists as a cost only (and cleanup's rule discard) |
| 15 | `trigger:SpellCast` | supported | (0.3.37) `castSpell` (601.2i): source {of: spell} over the spell as cast (types, subtypes, supertypes, colours, controller); a copy is not cast (707.10) |
| 16 | `effect:LoseLife` | supported | effect `loseLife` (target or fixed player set) |
| 17 | `effect:PumpAll` | partial | (0.3.36) a triggered `pump` over a group ("Samurai creatures you control get +1/+1", the set locked at resolution, 611.2c). Missing: in spells and activated abilities (`resolutionAffected`, O-5) |
| 18 | `trigger:Attacks` | supported | `attacks` (self and watchers), also in a list ("whenever ~ enters or attacks", `orOn`, 0.3.26) |
| 19 | `effect:Effect` | missing | no temporary rules effects or emblems |
| 20 | `effect:Dig` | partial | (0.3.56) `lookTop` in triggered abilities: look at the top N, take at most one that matches, the rest to the bottom in a random order (N = 1: stays on top, or may go to the graveyard). Missing: taking more than one, from spells and activated abilities, exiling cards to play later |
| 21 | `effect:ChangeZone[Battlefield->Hand]` | supported | `moveZone` to `hand`, target permanent |
| 22 | `effect:ChangeZone[Graveyard->Hand]` | missing | no graveyard card targets (`targetModeNotOnCard`); (0.3.55) only "return the card that just died" on a dies trigger (`zoneReturns.diedCard`) |
| 23 | `effect:Animate` | partial | type and P/T changes exist as statics (`changeTypes`, `setPT`); "becomes a creature until end of turn" as a resolving effect is missing (O-5) |
| 24 | `keyword:Trample` | supported | keyword `trample` |
| 25 | `effect:Sacrifice` | partial | a cost; and (0.3.27) a triggered ability's "sacrifice it" (self). Missing: a chosen sacrifice ("sacrifice a creature", O-29), in spells and activated abilities |
| 26 | `effect:ChangeZone[Graveyard->Battlefield]` | missing | no graveyard card targets |
| 27 | `effect:Tap` | partial | (0.3.36) activated `tap` (target creature, 701.26a). Missing: in spells and triggered abilities, "tap all" |
| 28 | `replace:Moved` | partial | `zoneChange`/`dies` with `skip` or `moveZone`; self entry replacements (`enterTapped`, `enterUntapped`, `enterWithCounters`, `unless`; 0.3.38: `unless` opponents, reveal from hand, enter as a copy, choose a type or colour; tokens too); (0.3.38) other-scope `enterTapped` ("[selector] enter tapped"). Missing: other other-scope entry nodes, a pay-life optional cost (shock lands) |
| 29 | `effect:Charm` | missing | no modal spells |
| 30 | `effect:Counter` | supported | effect `counter` (target spell) |
| 31 | `effect:ChangeZone[Library->Battlefield]` | supported | `search` to `battlefield`/`battlefieldTapped`, any number of cards (0.3.18); own library only (O-21) |
| 32 | `keyword:Equip` | supported | `equip` expansion, `attach`, 704.5n |
| 33 | `trigger:DamageDone` | supported | `dealsDamage` (self; watchers on combat damage); `isDealtDamage` (self and watchers, any damage, once per damage event; 0.3.26) |
| 34 | `effect:Scry` | missing | — |
| 35 | `keyword:Vigilance` | supported | keyword `vigilance` |
| 36 | `static:ReduceCost` | supported | (0.3.21–0.3.23) static and self `costModifier`: reduce or increase spells and activated abilities (generic reductions only), fixed or counted amounts (`per`, `totalManaValue`; counts can now name tokens, 0.3.23); the commander tax is added before them (903.8) |
| 37 | `keyword:Flash` | supported | keyword `flash`; (0.3.55) `castAsThoughFlash`: you may cast [selector] spells as though they had flash |
| 38 | `effect:Mill` | missing | — |
| 39 | `effect:ChangeZone[Battlefield->Exile]` | supported | `moveZone` to `exile`, target permanent |
| 40 | `keyword:Haste` | supported | keyword `haste` |
| 41 | `effect:Untap` | missing | untapping exists as a cost only |
| 42 | `effect:ChangeZone[Library->Hand]` | supported | `search` to `hand`; own library only (O-21) |
| 43 | `keyword:Etbcounter` | supported | self entry `enterWithCounters` (p1p1) |
| 44 | `static:CantBlockBy` | partial | keywords `cant_block`, `cant_attack`, `menace`; (0.3.36) `cant_be_blocked`, protection from a colour (blocking, 702.16e), landwalk (702.14). Missing: "can't be blocked by [selector]" in general |
| 45 | `effect:DamageAll` | partial | `damage` to fixed sets (each player, each opponent, each creature, each creature opponents control); no general selector |
| 46 | `keyword:Reach` | supported | keyword `reach` |
| 47 | `effect:Regenerate` | missing | — |
| 48 | `effect:DestroyAll` | partial | `destroyAll` (each creature); "destroy all [selector]" isn't routed through `Selectors` yet (O-4) |
| 49 | `keyword:Cycling` | missing | — |
| 50 | `keyword:Kicker` | missing | — |
| 51 | `keyword:Defender` | supported | keyword `defender` |
| 52 | `keyword:First` | supported | keywords `first_strike`, `double_strike` |
| 53 | `keyword:Flashback` | missing | — |
| 54 | `effect:GainControl` | supported | effect `gainControl` (target creature; until end of turn or indefinite), static `setController` |
| 55 | `keyword:Lifelink` | supported | keyword `lifelink` |
| 56 | `keyword:Deathtouch` | supported | keyword `deathtouch` |
| 57 | `keyword:Menace` | supported | keyword `menace` |
| 58 | `effect:ChangeZone[Graveyard->Exile]` | missing | no graveyard card targets |
| 59 | `effect:CopyPermanent` | supported | `copyPermanent` (Clone, token copy; layer 1) |
| 60 | `effect:Attach` | partial | `attach` (equip, living weapon, reconfigure); (0.3.28) a triggered "attach target Equipment you control to it" (603.3d target); (0.3.36) "attach it to target creature you control; that creature gains ..." (Celestial Armor). Missing: Auras (O-10) |

**Totals:** supported 31, partial 14, missing 15 (0.3.56: #20 Dig missing → partial; 0.3.27: #25 Sacrifice missing → partial; 0.3.36: #17 PumpAll, #27 Tap, #44 CantBlockBy missing → partial; 0.3.37: #15 SpellCast missing → supported). The first missing blocks in the note's order: #12 Enchant (O-10, walkthrough
reviewed), #14 Discard, #19 Effect, #22 Graveyard→Hand.

**Outside the 60 blocks** (milestone 1, 0.3.26): trigger events `blocks` and `becomesBlocked` (509.3a/c, self and watchers) and
keyword `bushido` N (702.45). "Becomes tapped", "becomes the target", "beginning of combat" and "put into a graveyard from the
battlefield" are milestone 3.

**Outside the 60 blocks** (card batch 1, 0.3.36): keywords `protection` from colours or from each colour outside the commander's
identity (702.16, all four parts: targeting, attaching, blocking, damage), `shroud` (702.18), landwalk (702.14), a granted ward with
its cost (702.21), equip with a quality (Equip legendary / Human / commander, 702.6c), triggers on the trigger object ("that Dragon gains
double strike", "destroy that creature") and a blocks/becomesBlocked partner ("a creature with deathtouch").

**Outside the 60 blocks** (card batch 2, 0.3.37): trigger events `becomesTapped` (701.26a) and `becomesTarget` (601.2i, 602.2b,
603.3d; `by` an opponent or you), `attacks` `alone` (506.5), "if it entered untapped" (`entered`), selector fields `attachedBy`
("enchanted or equipped") and `anyOf` ("creature or Vehicle"), intervening-if `controls` with any selector and `atLeast`, and `is`
(this object matches). Not yet: "beginning of combat"; `becomesTarget` from a copy or a changed target (O-44).

**Outside the 60 blocks** (card batch 3, 0.3.38): transforming double-faced cards (`layout: "dfc"`, `faces`, effect `transform`;
712, 701.27), "whenever you attack with at least N [selector]" (508.3d), selector fields `anyKeywords`, `notKeywords`,
`attackedThisTurn` and `chosen`, opponents counted in `unless` and `activateIf`. Not yet: Phyrexian mana (O-45), modal
double-faced and split cards, preparation (723, batch 5).
