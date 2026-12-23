# engine-player-0.3.57

The MTG engine as a library for player programs (`mtg-play`): the **player surface `PlayerApi` 1.13.0**, documented in
`PLAYER_API.md` (in this folder). This folder is a framework-dependent `dotnet publish -c Release` (`-p:DebugType=none`) of
`src/MtgEngine`, built from the commit `BUILD.txt` names (engine E9a, ruling ENGINE-2026-12-23-e9a-equip-casting-costs; the
commit that adds this folder changes no code): engine 0.3.57, Card DSL 0.40. PlayerApi 1.13.0 adds one request type a player program must answer, `AlternativeCostRequest` (PLAYER_API.md §4i). Since 0.3.53 a seat may get an `OptionalEffectRequest` and a `SearchLibraryRequest` from an opponent's spell (Path to Exile). A .NET 10 build: reference
`MtgEngine.dll` from a .NET 10 project (`Microsoft.NETCore.App` 10.0.x); it has no package dependencies. A player program is
given only a `PlayerSeat` (`GameEngine.Seat(seat)`); only the members PLAYER_API.md §1, §4a, §4c, §4d, §4e, §4f, §4g, §4h and §4i list are promised.
The same `MtgEngine.dll` (byte-identical) is in `engine-checkcard-0.3.57/`. Verify the files with `sha256sum -c SHA256SUMS`
(it lists every file in this folder, this README and `BUILD.txt` included). `BUILD.txt` gives the commit, the SDK and the
command; CI's `dist-check` job rebuilds the folder from them and compares every file byte for byte.
Earlier builds are no longer kept here (ruling 767b7d2); the reviewer's `relay/` keeps the pinned and next versions.
