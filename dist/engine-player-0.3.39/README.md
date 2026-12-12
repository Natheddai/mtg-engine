# engine-player-0.3.39

The MTG engine as a library for player programs (`mtg-play`): the **player surface `PlayerApi` 1.3.0**, documented in
`PLAYER_API.md` (in this folder). This folder is a framework-dependent `dotnet publish -c Release` (`-p:DebugType=none`) of
`src/MtgEngine`, built from the commit `BUILD.txt` names (engine PR 14, rulings ENGINE-2026-12-12-72e517c-card-text and
191d33b; the commit that adds this folder changes no code): engine 0.3.39, Card DSL 0.27. PlayerApi 1.3.0 is a minor version
over 1.2.0: members were added and none removed. It adds `CardFactsView.Abilities` (printed activated abilities as
sentences), `AvailableAction.Sentence`, `AbilityTargetsRequest.Sentence`, `SearchLibraryRequest.Sentence`, and
`CardDefinitions` on the search, arrange and assign requests (the definitions the seat is choosing among, sent only to the
seat that searches). These are not serialized: game logs and the fuzz digest are unchanged from 0.3.38. A .NET 10 build:
reference `MtgEngine.dll` from a .NET 10 project (`Microsoft.NETCore.App` 10.0.x); it has no package dependencies. A player
program is given only a `PlayerSeat` (`GameEngine.Seat(seat)`); only the members PLAYER_API.md §1 and §4a list are promised.
The same `MtgEngine.dll` (byte-identical) is in `engine-checkcard-0.3.39/`. Verify the files with `sha256sum -c SHA256SUMS`
(it lists every file in this folder, this README and `BUILD.txt` included). `BUILD.txt` gives the commit, the SDK and the
command; CI's `dist-check` job rebuilds the folder from them and compares every file byte for byte.
