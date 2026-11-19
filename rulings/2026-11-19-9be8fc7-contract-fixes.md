# Reviewer ruling — engine `9be8fc7`: B2 approved; next slice = contract fixes (before D1)

**Model: Opus** (switch before sending). Replaces the earlier unsent `ENGINE-ruling-contract-fixes-after-B2.md`.

## 1. Verdict on `7ed61a8..9be8fc7`
**Approved.** Reviewer checked: CI green on head `9be8fc7` (and `212f413`); report gates line, reach counters all > 0, golden logs and A2 digest unchanged; diffs of `Engine.cs`, `Objects.cs`, `Decisions.cs`, `Effects.cs`, `ReplacementOrder.cs`.
- **v0.7 confirmed** (I13: v0.6 enums/properties are closed, so the new vocabulary needs a version) and the `since` gating. Good call.
- The 302.6 behaviour change (`{T}: add` on a creature is now summoning-sick) is correct per 302.6; accepted.
- `9be8fc7` (613.1f for activated abilities) accepted as a reported fix of own earlier work.
- Note, no action now: new state fields are `List<…>` (`AffectedIds`, `Effects`), not immutable collections. Same pattern as existing `RemoveSubtypes`; it falls under the owed I2 item.

## 2. Answers to your asks
**Ask 1 — F1 SBA loop: Reading A.** First entry for `docs/cr/INTERPRETATIONS.md` (see §4):
- Level 1, CR 704.3: the game "performs all applicable state-based actions … If any state-based actions are performed as a result of a check, the check is repeated." The game performs the action; 614.6 says the replaced *event* never happens, not that no action was performed. CR 704.7's example (Lich's Mirror replacing an SBA game loss, "you keep playing") treats a replaced SBA as handled by that check.
- Level 4 (judge source, persuasive): Irina Samonova, L2 judge, "State-Based Actions", https://cantrip.ru/en/mtg-judge/SBA.shtml — on Lich's Mirror replacing an SBA loss: "Since one SBA has happened (even though the player didn't actually lose, the action was completed and replaced by an effect), SBA are checked again."
- Consequence: a skip that leaves the creature lethally damaged repeats forever with only mandatory actions → **the game is a draw** (104.4b, 733.4). A 616.1 order choice inside the loop is a required choice, not an optional action; treat the loop as mandatory. **This last point is not settled by any source I found: record it as a declared approximation in DECISIONS.**
- Implementation stays in **D1** with its walkthrough (needs the pause staging), as you proposed. Under Reading A you may not need the skipped set at all: detecting "a check performed actions and left the game state identical" may be enough. Decide in the D1 walkthrough.

**Ask 2.** Finding 1 (layer 2/4 applicability not re-checked after dependency, 613.8a) → **D1** walkthrough (D1 already owns layers). Finding 2 (activated abilities read printed, not copy-effective, 707.2) → no copy slice is scheduled. If any **supported** card can make a permanent a copy, that card must now load as unsupported (`Unimplemented`, reason citing 707.2) in this slice. If none can, state that with the manifest evidence and keep it in HANDOFF.

**Ask 3.** Confirmed (see §1).

## 3. Next slice: contract fixes (0.3.x), then stop
Source: compiler `6b4a346` (re-pin to 0.3.1 + Python port of `ManifestOracle`), findings F1–F5. Reviewer reproduced F1 on **both** published schemas with a Draft 2020-12 validator. This v0.7 file is rejected: *"… is valid under each of …"* (`$defs/ability` `oneOf` matches both the legacy `activatedAbility` and the new definition):
`{"schemaVersion":"0.7","cards":[{"id":"plains","name":"Plains","oracleId":"plains-t","types":["Land"],"colorIdentity":["W"],"abilities":[{"kind":"activated","costs":[{"cost":"tap"}],"effects":[{"node":"addMana","color":"W","target":{"of":"player","controller":"you"}}]}]}]}`
Your tests didn't catch this because no test validates cards against the published JSON schema with a standard validator.

| # | Finding | Required |
|---|---|---|
| F1 | `ability` `oneOf` double-match rejects every valid v0.6/v0.7 activated ability. | Fix so a valid one matches exactly once. Run `schema-diff`; if `versionOk:false`, cut a new version name (I13); never patch a published version in place. Ablation shown failing. |
| F1b | No schema conformance check. | Add a CI job step (Python + `jsonschema`, outside both engine projects, so the no-NuGet rule holds) that validates every file in `contract/examples-v06/` (below) and every test card the engine emits as v0.6+ against its stamped schema. A SKIP fails CI. |
| F2 | No v0.6+ examples, no lowering spec; examples use `Test` ×9, `Hound`, `Seraph` (none in the CR 205.3 table of 2026-11-06); `addMana` amount. | New folder `contract/examples-v06/` (`examples/` stays frozen): the 30 lowered by the engine's own lowering, stamped at the current version, each with its expected verdict. Add a lowering section to `COMPILER_README.md`. `addMana.amount` exists since 0.7, so state that in the README. |
| F3 | Oracle accepts `kind: spell` in `abilities`; schema rejects. | Schema is checked first; the oracle assumes schema-valid input. Say so in the oracle header. If the loader would accept it, that's a bug: fix it. |
| F4 | `selfExcludes_definition` is unreachable. | Remove it, or show a reachable case with a test. |
| F5 | Reference oracle compares raw JSON text (`"player"` ≠ `"player"`). | Decoded values are correct. Fix wherever raw text is compared (reference and/or loader); test with an escaped key and value. |
| R3 | Your finding 3: `schema-diff` misses added `properties`. | Fix it: a gap in the tool that enforces I13 is a gate bug. Re-run on v0.6→v0.7 and report whether `versionOk` still holds. |

**Cross-check.** Attached `oracle_v06_random.jsonl` (2,000 lines, sha256 `d069889c89cf8f8fc7e5fabd7d4562090520dde01ffe6b5069507aaeb0ab283b`), from the compiler. Each line: `{n, file, schemaValid, verdict:{supported, cause, causes}}`.
- Verify the hash; commit it unchanged to `tests/fixtures/`.
- Add a test that runs the **loader** on each `file` and compares `supported` and `cause`. The Python CI step checks `schemaValid`.
- Expected: 2,000/2,000 after the fixes. Report every mismatch with its `n`, both verdicts and which side is wrong. Never edit the fixture to pass; if the compiler is wrong, say so.
- Publish your verdicts as `contract/oracle/verdicts-random-2000.jsonl` (same `n`).

## 4. CLAUDE.md addition (own docs commit)
Add under Hard rules:
> **Rules interpretations.** When the CR is vague, silent or seems to conflict, the reviewer supplies a ruling with source and authority level: 1 CR text; 2 official Wizards card rulings / release notes; 3 Wizards rules-team statements; 4 judge sources (persuasive only). Record each in `docs/cr/INTERPRETATIONS.md` (ID, question, ruling text, source URL, date, level, test name once one exists), pin it with a test, and cite the ID in code. Never decide one from memory. If no source settles it, record a declared approximation in DECISIONS.

Create `docs/cr/INTERPRETATIONS.md` with **INT-1** = §2 Ask 1 (test name: "pending D1").

## 5. Gates
Both shapes + 1000 fuzz green; golden logs identical; `capabilities` diff stated; CHANGELOG; contract pack refreshed (new schema + schema-diff if cut, `COMPILER_README.md`, `examples-v06/`, verdicts file); SHA256SUMS of the new and changed contract files in the report. Report per the CLAUDE.md template. Push, CI green, stop.
