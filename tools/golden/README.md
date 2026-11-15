# Golden logs from engine 0.2.19 (base 1cad938)

`src/MtgEngine.Tests/golden/*.json.gz` are event logs of eight seeded mana-aware fuzz games, written by the **0.2.19** engine
(commit 1cad938, before any 0.3.0 change), each with the SHA-256 `stateHash` of the state that engine rebuilt from the log.
`V06ReplayTests.Test_Golden_Pre030Logs_ReplayToTheSameState` folds each log with the current engine's `RebuildFromLog` and
requires the identical hash (ruling 1cad938 slice A, gate 3: replay of pre-0.3.0 logs equal).

`GoldenGen.cs.txt` is the generator as it was run (a test added to a scratch worktree of 1cad938, with `FuzzTests.LastEngine`
set inside `ValidateState`); it is documentation, not part of the build. To regenerate: check out the base, add the file and the
one-line hook, `GOLDEN_DIR=<dir> dotnet run --project src/MtgEngine.Tests -- only GoldenGen`. Never regenerate with a newer
engine: the point of the files is that an OLDER engine wrote them.

## Order trace (slice A2 gate, ruling 7cf8241)
`A2OrderGateTests` hashes every non-empty `LayerEntriesFor` result over these logs, the `LayerTests`/`CopyTests` scenario
engines and six dependency scenarios. Its expected constants were recorded by running the same test file (plus the
`ValidateStateObserver` hook lines) in a scratch worktree of **7cf8241**, before any A2 layer change, with
`A2_TRACE_RECORD=1 dotnet run --project src/MtgEngine.Tests -c Release -- only A2OrderGateTests`:
54,293 lists, 3,869 layer-2/4 lists with two or more entries, 238 of them ordered by dependency rather than timestamp,
sha256 `B079F5E1…CCDE8A`.

Since 0.3.1 the six dependency scenarios are folded from `src/MtgEngine.Tests/golden/a2-dep/a2-dep{0..5}.json.gz`, logs the
**c365f17** engine (A2 as approved, before slice B1) wrote by running the scenarios (the generator was three lines added to
`DependencyScenarios` in a scratch worktree, writing `{"log": ...}` gzipped). Slice B1's 302.6 fix makes a live run play a
different game (control-changed creatures are sick), so the gate reads these fixed inputs. `PlayerTurnBeganEvent` (new in B1)
is skipped and timestamps are printed as the pre-B Seq, so the digest is still the one recorded at 7cf8241.
