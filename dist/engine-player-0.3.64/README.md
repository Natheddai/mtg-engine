# engine-player-0.3.64

The MTG engine as a library for player programs (`mtg-play`): the **player surface `PlayerApi` 1.20.0**, documented in
`PLAYER_API.md` (in this folder). This folder is a framework-dependent `dotnet publish -c Release` (`-p:DebugType=none`) of
`src/MtgEngine`, built from the commit `BUILD.txt` names (Auras, ruling ENGINE-2026-12-24-auras; the
commit that adds this folder changes no code): engine 0.3.64, Card DSL 0.43. PlayerApi 1.20.0 adds a kind to a known question: `EntryChoiceRequest` with `EntryKind` `enchant`, what an Aura that enters without being cast enchants (§4o). 1.19.0 added creatures to the question about mana sources: `ManaSourcesRequest.Convoke` / `SuggestedConvoke`, answered with `ManaSourcesResponse.Convoke` (§4n); a program that leaves them out is refused when mana alone is not enough. 1.18.0 added a request a player program must answer, `ChooseXRequest`, and new fields on two others (`LibraryLookRequest.Groups`, `ChooseCopyTargetsRequest.Count`; §4m). 1.17.0 added two, `ChooseModesRequest` and `GiftRequest` (§4l). 1.16.0 added a question: `OptionalEffectRequest.Cost` (§4k), asked of the player whose spell or ability targeted a creature with ward. 1.15.0 added `ManaPile.Kept`; since 1.14.0 a player program must answer `ProliferateRequest` (§4j). Since 0.3.53 a seat may get an `OptionalEffectRequest` and a `SearchLibraryRequest` from an opponent's spell (Path to Exile). A .NET 10 build: reference
`MtgEngine.dll` from a .NET 10 project (`Microsoft.NETCore.App` 10.0.x); it has no package dependencies. A player program is
given only a `PlayerSeat` (`GameEngine.Seat(seat)`); only the members PLAYER_API.md §1, §4a, §4c, §4d, §4e, §4f, §4g, §4h, §4i, §4j, §4k, §4l, §4m, §4n and §4o list are promised.
The same `MtgEngine.dll` (byte-identical) is in `engine-checkcard-0.3.64/`. Verify the files with `sha256sum -c SHA256SUMS`
(it lists every file in this folder, this README and `BUILD.txt` included). `BUILD.txt` gives the commit, the SDK and the
command; CI's `dist-check` job rebuilds the folder from them and compares every file byte for byte.
Earlier builds are no longer kept here (ruling 767b7d2); the reviewer's `relay/` keeps the pinned and next versions.
