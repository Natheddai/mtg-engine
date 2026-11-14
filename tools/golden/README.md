# Golden logs from engine 0.2.19 (base 1cad938)

`src/MtgEngine.Tests/golden/*.json.gz` are event logs of eight seeded mana-aware fuzz games, written by the **0.2.19** engine
(commit 1cad938, before any 0.3.0 change), each with the SHA-256 `stateHash` of the state that engine rebuilt from the log.
`V06ReplayTests.Test_Golden_Pre030Logs_ReplayToTheSameState` folds each log with the current engine's `RebuildFromLog` and
requires the identical hash (ruling 1cad938 slice A, gate 3: replay of pre-0.3.0 logs equal).

`GoldenGen.cs.txt` is the generator as it was run (a test added to a scratch worktree of 1cad938, with `FuzzTests.LastEngine`
set inside `ValidateState`); it is documentation, not part of the build. To regenerate: check out the base, add the file and the
one-line hook, `GOLDEN_DIR=<dir> dotnet run --project src/MtgEngine.Tests -- only GoldenGen`. Never regenerate with a newer
engine: the point of the files is that an OLDER engine wrote them.
