# engine-player-0.3.41

The MTG engine as a library for player programs (`mtg-play`): the **player surface `PlayerApi` 1.5.0**, documented in
`PLAYER_API.md` (in this folder). This folder is a framework-dependent `dotnet publish -c Release` (`-p:DebugType=none`) of
`src/MtgEngine`, built from the commit `BUILD.txt` names (engine PR 16, rulings ENGINE-2026-12-17-combat-preview and
credit-rules, review bb8ae06; the commit that adds this folder changes no code): engine 0.3.41, Card DSL 0.27. PlayerApi 1.5.0
is a minor version over 1.4.0: members were added and none removed. `PlayerSeat.PreviewCombat` and `PreviewBlocks` answer
"what happens if these attack and those block" on a sandbox copy that never changes the game (I24; PLAYER_API.md §4c);
`AvailableAction.IsManaAbility`, `AvailableAction.TargetsRequired` and `CardFactsView.EntersTapped` are new and not serialized.
The engine now enforces menace and every "can't be blocked except by N or more" minimum when blockers are declared. A .NET 10
build: reference `MtgEngine.dll` from a .NET 10 project (`Microsoft.NETCore.App` 10.0.x); it has no package dependencies. A
player program is given only a `PlayerSeat` (`GameEngine.Seat(seat)`); only the members PLAYER_API.md §1, §4a and §4c list are
promised. The same `MtgEngine.dll` (byte-identical) is in `engine-checkcard-0.3.41/`. Verify the files with
`sha256sum -c SHA256SUMS` (it lists every file in this folder, this README and `BUILD.txt` included). `BUILD.txt` gives the
commit, the SDK and the command; CI's `dist-check` job rebuilds the folder from them and compares every file byte for byte.
