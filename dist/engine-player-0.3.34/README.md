# engine-player-0.3.34

The MTG engine as a library for player programs (`mtg-play`): the **player surface `PlayerApi` 1.1.0**, documented in
`PLAYER_API.md` (in this folder). This folder is a framework-dependent `dotnet publish -c Release` (`-p:DebugType=none`) of
`src/MtgEngine`, built from the code of `2f9a9ab` (engine PR for ruling 84d2701; the commit that adds this folder changes no code):
engine 0.3.34, Card DSL 0.24. **New in 1.1.0 (additive):** mana abilities while paying (CR 601.2g, 605.3a), `ManaSourcesRequest` /
`ManaSourcesResponse` (PLAYER_API.md §4a): an activation's targets are those the pool plus the seat's {T}-only mana sources can pay
for, and when the pool is short after targets are chosen the engine asks which sources to tap (with a suggestion). It is never asked
when the pool already pays. **This is the first .NET 10 build:** reference `MtgEngine.dll` from a .NET 10 project
(`Microsoft.NETCore.App` 10.0.x); it has no package dependencies. A player program is given only a `PlayerSeat`
(`GameEngine.Seat(seat)`): its view, its pending request, a submit for its seat, and card facts it may know; the runner keeps the
engine, the log and the seed (PLAYER_API.md §0). Only the members PLAYER_API.md §1 and §4a list are promised; everything else public
is engine-internal. The same `MtgEngine.dll` (byte-identical) is in `engine-checkcard-0.3.34/`. Verify the files with
`sha256sum -c SHA256SUMS` (it lists every file in this folder, this README included). A second publish from clean Release outputs
in the same environment (.NET SDK 10.0.115) was byte-identical; reproducibility elsewhere is not verified.
