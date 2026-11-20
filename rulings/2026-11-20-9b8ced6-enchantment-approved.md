# Engine ruling — 25c99d4..ca22cad (plain Enchantment)

Reviewer model: Claude Opus 5.5 · Date: 2026-11-20 · **Builder model: Opus** (E walkthrough).

## Verdict
**Approved.** CI green on `ca22cad`. The `activatedTargets.attach` answer, with its live test and old-line failure, is exactly what the compiler needed. Not working around the denied `add_repo` was correct.

## Asks
1. **Corpus:** it now comes through the reviewer's repo, which you can already read: `Natheddai/mtg-reviewer` `relay/compiler-corpus-8ba2d48/oracle_v06_random.jsonl` (sha256 `6fd74559…6320b`, copied from mtg-compiler `8ba2d48`). Use your existing path `tests/fixtures/`. The ruling's `tests/golden/` was the compiler's path. Re-vendor it as the **first commit of the E slice**: regenerate the expected-diff and list the changed lines. CI green; you may chain into the walkthrough.
2. **The E walkthrough doesn't wait;** after the re-vendor commit it proceeds as ruled in 669541a §3. "Which of the 40 become loadable" is answered against 0.3.6 plus E. Enchantment-bearing scenario cards count as loadable where they're plain.

Stop after the walkthrough.
