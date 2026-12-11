# engine-player-0.3.36

The MTG engine as a library for player programs (`mtg-play`): the **player surface `PlayerApi` 1.1.0**, documented in
`PLAYER_API.md` (in this folder). This folder is a framework-dependent `dotnet publish -c Release` (`-p:DebugType=none`) of
`src/MtgEngine`, built from the code of `c517cff` (engine PR 11, ruling ENGINE-2026-12-11-3e2c7b6; the commit that adds this
folder changes no code): engine 0.3.36, Card DSL 0.25. The player surface is 1.1.0 as in 0.3.34/0.3.35; 0.3.36 adds card
vocabulary (card batch 1: protection, shroud, landwalk, granted ward, "can't be blocked", granted abilities, Equipment
conditions) and one fix of §4's promise: an untargeted activation offered with a mana plan is now paid while paying
(`ManaSourcesRequest`, PLAYER_API.md §4a), like a targeted one (finding F3). A .NET 10 build: reference `MtgEngine.dll` from a
.NET 10 project (`Microsoft.NETCore.App` 10.0.x); it has no package dependencies. A player program is given only a `PlayerSeat`
(`GameEngine.Seat(seat)`); only the members PLAYER_API.md §1 and §4a list are promised. The same `MtgEngine.dll`
(byte-identical) is in `engine-checkcard-0.3.36/`. Verify the files with `sha256sum -c SHA256SUMS` (it lists every file in this
folder, this README included). Built with .NET SDK 10.0.115; a second publish on the same machine gave the same `MtgEngine.dll`.
