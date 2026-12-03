# Engine ruling — computed amounts (684f7ce, 0.3.25, schema v0.18) → approved; next: trigger events the four commanders need (milestone 1, slice 2)

Reviewer model: Claude Opus 5.5 · Date: 2026-11-29, **narrowed 2026-11-30 before any builder fetched it** (milestone 1 re-decided by the user: see `ROADMAP.md`) · **Builder model: Opus** (new trigger events in combat and damage, and a keyword). Fresh chat. Roadmap: **milestone 1**, the list "What's left of milestone 1" (Konda, Vrondiss, Frodo).

**In plain terms:** numbers worked out during the game now work. Dáin's attack trigger deals the Dwarf count to each opponent. The next slice adds the triggers your commanders need:
- **Konda's bushido:** whenever he blocks or becomes blocked, he gets +5/+5 until end of turn.
- **Vrondiss's enrage:** whenever she's dealt damage.
- **Frodo's "whenever Frodo enters or attacks":** one ability with two trigger events.

The commanders' other pieces come in the next slices: tokens from triggers, attaching, prevention and dice. It costs one Opus session. Nothing is needed from the user.

## Verdict on 684f7ce
- CI `test` and `lint` success on `684f7ce`; `lint` on `a56892b` (report only). Ruling `9571415` committed verbatim (byte-compared). The code tree of `684f7ce` is `8c02061` plus `dist/` and HANDOFF.
- **Reviewer's own runs:** gate 1 `780 passed, 0 failed`, `RESULT: ALL PASS`, CZ-REACH unchanged. **Code-level ablations** in a copy: removing the 107.1b floor in `Amounts.Evaluate` fails `Test_CA_NegativePower_IsZero`, and ignoring `times` fails `Test_CA_Times_TwoLifeForEachCreatureYouControl`. Your three switch ablations and the D57 IL test cover the rest.
- **Read of `Amounts.cs`** and its callers. One reader: counted cost amounts go through `Amounts.Count`/`TotalManaValue` (D57), so a count means the same thing in a cost and in an effect. 608.2h is followed: read once when the effect is applied, remainders carry the number, and an object that left uses the `LastKnown` of its logged move. 107.1b: floor 0. Selectors read through the characteristics view (I21), controllers derived (I23). Checker 0.3.25: `sha256sum -c` passes; relayed with the contract.
- The 1000-game log digest is identical before and after: good evidence.
- **Deviation 1 accepted, and my example was wrong:** a creature bounced in response makes Swords to Plowshares' only target illegal, so it is countered (608.2b) and nothing reads the amount. The real LKI case on that card is different: the spell's **own earlier effect** moves the target (exiles it), and its later effect reads the creature's power. Add that test this slice (item 5): a two-effect spell, exile target creature, then gain life equal to `statOf target` power, where the gain reads the last known power. Use a test card; "its controller gains" stays an open item (O-27).
- The other deviations and the fix outside the slice (the 0 amount tail, 119.10) are accepted. Your fixture-cause bug was found by your own check before the push: good.

## Next: commander trigger events (0.3.26, schema v0.19)
1. **Blocks / becomes blocked**, for "~" and for a selector. 509.3a: "whenever [a creature] blocks" triggers once each combat for that creature, even if it blocks several. 509.3c: "becomes blocked" triggers once, even if several creatures block it. 509.3f: the characteristics at the moment it blocks or becomes blocked.
2. **Bushido N** (702.45a: "Whenever this creature blocks or becomes blocked, it gets +N/+N until end of turn"). A keyword that **is** that triggered ability, built from items 1 and 3 and the existing pump, not a separate code path. 702.45b: several instances each trigger. Konda: bushido 5.
3. **One ability, several trigger events** ("whenever ~ blocks or becomes blocked", "whenever ~ enters or attacks"): an ability whose trigger is a list of events. 603.2c: it triggers once per event that occurs; combat makes "blocks" and "becomes blocked" separate events, so one creature can't do both in the same combat.
4. **Is dealt damage**, for "~" and for a selector ("a Dragon you control"). One trigger per damage event, however much damage is in it (603.2c; combat damage is one event, 510.2). Prevented damage triggers nothing (603.2g). Vrondiss's enrage.
5. **Also:**
   - the LKI test above;
   - `docs/BLOCK_MAP.md` brought up to 0.3.25 (its header still says `count` isn't implemented), and from now on updated in every slice that changes the vocabulary;
   - O-23: make `A2OrderGateTests` print its seed and the state on failure, so the next occurrence can be diagnosed.

For each event: it fires from the logged fact (I3), and the trigger is created as a logged pending trigger (I7); watchers fire once per trigger group (I22). **Moved out of this slice to milestone 3** (no commander needs them): cast, becomes tapped, becomes the target, beginning of combat, put into a graveyard from the battlefield.

**Tests:** Konda with bushido 5 blocking and blocked by two creatures (one trigger each combat, +5/+5 until end of turn, gone at cleanup); two bushido instances; Vrondiss dealt combat damage by two attackers (one trigger); prevented damage (no trigger); "enters or attacks" on a test card (each event triggers it). Every scenario with `ValidateState` and replay equality, and per-commit ablations. **The 1000 games keep their bytes** (state the digest again). Schema v0.19 + schema-diff (minor) + `COMPILER_README.md` with one example per event and for bushido.

**Last commit:** republish the checker as `dist/engine-checkcard-0.3.26`.

## Report
The usual template, plus 2–3 Magic scenarios. For example: Konda blocks a 4/4, becomes an 8/8 until end of turn and survives; and Vrondiss is dealt combat damage by two attackers at once, and enrage triggers once.
