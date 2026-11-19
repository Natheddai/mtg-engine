# Engine ruling addendum — re-vendor compiler corpus (2026-11-19)

Reviewer model: Claude Opus 5.5 · Builder model: **Sonnet** · Adds one item to ruling d6bfe2f; everything else there stands.

The compiler regenerated its random corpus against engine 0.3.3 and schema v0.8, schema-first: `tests/golden/oracle_v06_random.jsonl`, sha256 `e7e2371b9a43c22e5142cabed64ac9251663b02dd4f96d5080f5d78c4870f767`, stamp 0.8. The user relays the file.

- Re-vendor it as the cross-check fixture and regenerate `contract/oracle/verdicts-random-2000.jsonl`.
- Expected result: every line equal and `expected-diff.json` empty. The compiler may still change verdicts while it ports `maxTargetedEffects` from the C#, so list any differences with which side is wrong; don't fix compiler-side ones.
- Do this as its own commit after the copy commit, before the walkthrough. T1; chaining is allowed if CI is green.
