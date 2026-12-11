# engine-player-0.3.37

The MTG engine as a library for player programs (`mtg-play`): the **player surface `PlayerApi` 1.1.1**, documented in
`PLAYER_API.md` (in this folder). This folder is a framework-dependent `dotnet publish -c Release` (`-p:DebugType=none`) of
`src/MtgEngine`, built from the code of `09c4d64` (engine PR 12, ruling ENGINE-2026-12-11-6233943; the commit that adds this
folder changes no code): engine 0.3.37, Card DSL 0.26. PlayerApi 1.1.1 is a patch over 1.1.0: no member was added or removed;
it records F3 (an untargeted activation offered with a mana plan is paid while paying, §4a) and that a triggered ability's
chosen target may now be any player's object (the target choice is offered the same way as before). 0.3.37 adds card
vocabulary (card batch 2: cast / becomes tapped / becomes the target triggers, attacks alone, hone and +1/+1 counters from
triggers, "that much damage"). A .NET 10 build: reference `MtgEngine.dll` from a .NET 10 project (`Microsoft.NETCore.App`
10.0.x); it has no package dependencies. A player program is given only a `PlayerSeat` (`GameEngine.Seat(seat)`); only the
members PLAYER_API.md §1 and §4a list are promised. The same `MtgEngine.dll` (byte-identical) is in
`engine-checkcard-0.3.37/`. Verify the files with `sha256sum -c SHA256SUMS` (it lists every file in this folder, this README
included). Built with .NET SDK 10.0.116; a second publish on the same machine gave the same `MtgEngine.dll`.
