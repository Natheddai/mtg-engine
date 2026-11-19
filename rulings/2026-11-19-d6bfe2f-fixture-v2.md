# Engine ruling addendum — trigger fixture v2 (2026-11-19)

Reviewer model: Claude Opus 5.5 · Builder model: **Sonnet** · Answers the fixture review of `triggered-abilities-01.reviewed.txt`.

## Verdict on the review
**All blocking findings confirmed. The reviewer missed them, and the review was right to stop before encoding.** One more of the same kind was found: T29 (Bob cast a sorcery on Alice's turn).

`triggered-abilities-01.v2.txt` replaces the reviewed file. Commit it as `tests/scenarios/perchance/triggered-abilities-01.txt` and don't commit the old one.

| ID | Fix applied |
|---|---|
| T24 | Spell is now "Destroy target creature you control, then create two 1/1 white Soldier tokens", targeting Piglet. Expected result unchanged (+3). This keeps Mourner/Watcher text identical across the pool. |
| T25 | Pre-existing Copper and duplicate hand text removed. Assembler + entering Copper = 2, no trigger. The "third artifact later" clause is dropped (that entry would be a new event, and it would trigger). |
| T32 | Bob starts at 20. |
| T13, T15, T16 | Mindloop Circlet has Flash everywhere (one text across the pool). |
| T22 | Shriveling Mist is an instant; +704.5f. |
| T29 | Bob's turn. Note added: Swarm dies too and triggers via look-back. |
| T18, T19, T32 | Sacrifice outlet added: Bonepit Altar, "Sacrifice a creature: Add {C}." (a mana ability, so no stack item of its own). |
| Names | T16 → Gloomcap Mourner; T37 → Widefield Resurgence. The reviewer checked by script that no name has two texts. |
| T33 | 603.3d; removed when it would be put on the stack. |
| Cites | T20 +611.2c, T21 +603.6a. |
| Ambiguities | T26/T35 instants in Bob's hand. T26/T28 destroy artifacts other than Assembler. T12 Druid controlled since the turn began (302.6). |

## Your asks
1. **Repo access:** the user will reopen this session with the repo attached. Do the session-start reads and baseline gates first, as usual.
2. **The ruling:** ruling `ENGINE-2026-11-19-d6bfe2f.md` plus the addendum `ENGINE-2026-11-19-addendum-corpus.md` (the user relays both) set the order. §3 there applies to this v2 file. Encode all 40. Mark disagreements that turn up while encoding `[Skip("disagrees: …")]` and list them; don't fix them.
