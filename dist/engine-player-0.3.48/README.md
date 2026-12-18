# engine-player-0.3.48

The MTG engine as a library for player programs (`mtg-play`): the **player surface `PlayerApi` 1.7.0**, documented in
`PLAYER_API.md` (in this folder). This folder is a framework-dependent `dotnet publish -c Release` (`-p:DebugType=none`) of
`src/MtgEngine`, built from the commit `BUILD.txt` names (engine E6a part 2, ruling ENGINE-2026-12-18-batch6a-part2; the
commit that adds this folder changes no code): engine 0.3.48, Card DSL 0.32. PlayerApi 1.7.0 (additive): a seat must answer
the new `ChooseObjectsRequest` and may see `AbilityCostChoiceRequest.SpellObjectId` (a spell's discard cost) and
`DiscardRequest.Reason` (an effect's discard); an activation's target request lists every legal target (PLAYER_API.md §4e). A .NET 10 build: reference
`MtgEngine.dll` from a .NET 10 project (`Microsoft.NETCore.App` 10.0.x); it has no package dependencies. A player program is
given only a `PlayerSeat` (`GameEngine.Seat(seat)`); only the members PLAYER_API.md §1, §4a, §4c, §4d and §4e list are promised.
The same `MtgEngine.dll` (byte-identical) is in `engine-checkcard-0.3.48/`. Verify the files with `sha256sum -c SHA256SUMS`
(it lists every file in this folder, this README and `BUILD.txt` included). `BUILD.txt` gives the commit, the SDK and the
command; CI's `dist-check` job rebuilds the folder from them and compares every file byte for byte.
Earlier builds are no longer kept here (ruling 767b7d2); the reviewer's `relay/` keeps the pinned and next versions.
