# engine-player-0.3.38

The MTG engine as a library for player programs (`mtg-play`): the **player surface `PlayerApi` 1.2.0**, documented in
`PLAYER_API.md` (in this folder). This folder is a framework-dependent `dotnet publish -c Release` (`-p:DebugType=none`) of
`src/MtgEngine`, built from the code of `f3b57a1` (engine PR 13, rulings ENGINE-2026-12-12-41a321a and 72e517c-batch3; the
commit that adds this folder changes no code): engine 0.3.38, Card DSL 0.27. PlayerApi 1.2.0 is a minor version over 1.1.1:
members were added and none removed. It adds `EntryChoiceRequest` (a choice made as a permanent enters: reveal, copy,
creature type, color), tagged mana (`ManaPool.Tagged`, `ManaPile`, `ManaPaymentResponse.FromPiles`), hybrid costs
(`ManaAllocation.HybridAs`, `ManaAllocation.ByRule`, `ManaPaymentResponse.HybridAs`), `ManaChoiceRequest.Combinations`, and
`PermanentView.Chosen` and `PermanentView.Transformed`; a reveal is log-only for now (open item O-46, PLAYER_API.md). 0.3.38
adds card vocabulary (card batch 3: lands and entering, restricted and rider mana, faces and transform, double strike with
first strike). A .NET 10 build: reference `MtgEngine.dll` from a .NET 10 project (`Microsoft.NETCore.App` 10.0.x); it has no
package dependencies. A player program is given only a `PlayerSeat` (`GameEngine.Seat(seat)`); only the members PLAYER_API.md
§1 and §4a list are promised. The same `MtgEngine.dll` (byte-identical) is in `engine-checkcard-0.3.38/`. Verify the files
with `sha256sum -c SHA256SUMS` (it lists every file in this folder, this README included). Built with .NET SDK 10.0.116; a
second publish on the same machine gave the same files.
