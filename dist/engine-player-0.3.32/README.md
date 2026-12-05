# engine-player-0.3.32

The MTG engine as a library for player programs (`mtg-play`): the **player surface `PlayerApi` 1.0.0**, documented in
`PLAYER_API.md` (in this folder). This folder is a framework-dependent `dotnet publish -c Release` (`-p:DebugType=none`) of
`src/MtgEngine`, built from the code of `22062bd` (the commit that adds this folder changes no code): engine 0.3.32, Card DSL 0.24.
Reference `MtgEngine.dll` from a .NET 8 project (`Microsoft.NETCore.App` 8.0.x); it has no package dependencies. A player program
is given only a `PlayerSeat` (`GameEngine.Seat(seat)`): its view, its pending request, a submit for its seat, and card facts it may
know; the runner keeps the engine, the log and the seed (PLAYER_API.md §0). Only the members PLAYER_API.md §1 lists are promised;
everything else public is engine-internal. The same `MtgEngine.dll` (byte-identical) is in `engine-checkcard-0.3.32/`. Verify the
files with `sha256sum -c SHA256SUMS` (it lists every file in this folder, this README included). A second publish from clean
Release outputs in the same environment (.NET SDK 8.0.134) was byte-identical; reproducibility elsewhere is not verified.
