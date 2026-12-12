# engine-player-0.3.40

The MTG engine as a library for player programs (`mtg-play`): the **player surface `PlayerApi` 1.4.0**, documented in
`PLAYER_API.md` (in this folder). This folder is a framework-dependent `dotnet publish -c Release` (`-p:DebugType=none`) of
`src/MtgEngine`, built from the commit `BUILD.txt` names (engine PR 15, rulings ENGINE-2026-12-12-d4d8d32-treasure-cancel and
0848ff3; the commit that adds this folder changes no code): engine 0.3.40, Card DSL 0.27. PlayerApi 1.4.0 is a minor version
over 1.3.0: members were added and none removed. A mana ability that taps and/or sacrifices its source (a Treasure) now counts
for `Affordable` and `ManaPlan` and is offered while paying (`Sacrifices` on `ManaStep` and `ManaSourceOption`, sacrificed
last); a cast or activation nothing can pay for is refused at its start with one message; `DecisionRequest.Cancelable` and
`CancelResponse` back out of a cast or activation before anything is committed (PLAYER_API.md §4a, §4b). The flags are not
serialized; `CancelResponse` is a logged response. A .NET 10 build: reference `MtgEngine.dll` from a .NET 10 project
(`Microsoft.NETCore.App` 10.0.x); it has no package dependencies. A player program is given only a `PlayerSeat`
(`GameEngine.Seat(seat)`); only the members PLAYER_API.md §1 and §4a list are promised. The same `MtgEngine.dll`
(byte-identical) is in `engine-checkcard-0.3.40/`. Verify the files with `sha256sum -c SHA256SUMS` (it lists every file in
this folder, this README and `BUILD.txt` included). `BUILD.txt` gives the commit, the SDK and the command; CI's `dist-check`
job rebuilds the folder from them and compares every file byte for byte.
