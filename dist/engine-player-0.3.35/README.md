# engine-player-0.3.35

The MTG engine as a library for player programs (`mtg-play`): the **player surface `PlayerApi` 1.1.0**, documented in
`PLAYER_API.md` (in this folder). This folder is a framework-dependent `dotnet publish -c Release` (`-p:DebugType=none`) of
`src/MtgEngine`, built from the code of `421e3e5` (engine PR for ruling deb93ed-card-pool; the commit that adds this folder changes no code):
engine 0.3.35, Card DSL 0.24. The player surface is unchanged from 0.3.34 (`PlayerApi` 1.1.0, including `ManaSourcesRequest`,
PLAYER_API.md §4a); 0.3.35 adds card vocabulary only (an Equipment's trigger that attaches it to a chosen creature; spells that
give target creature a keyword or +N/+M until end of turn). A .NET 10 build: reference `MtgEngine.dll` from a .NET 10 project
(`Microsoft.NETCore.App` 10.0.x); it has no package dependencies. A player program is given only a `PlayerSeat`
(`GameEngine.Seat(seat)`): its view, its pending request, a submit for its seat, and card facts it may know; the runner keeps the
engine, the log and the seed (PLAYER_API.md §0). Only the members PLAYER_API.md §1 and §4a list are promised; everything else public
is engine-internal. The same `MtgEngine.dll` (byte-identical) is in `engine-checkcard-0.3.35/`. Verify the files with
`sha256sum -c SHA256SUMS` (it lists every file in this folder, this README included). Built with .NET SDK 10.0.115; a second publish was not compared this time, and reproducibility elsewhere is not verified.
