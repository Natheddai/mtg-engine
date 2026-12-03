# engine-checkcard-0.3.28

The MTG engine's card checker (`check-card`), published for the compiler's CI (reviewer item R-5). This folder is a
framework-dependent `dotnet publish -c Release` (`-p:UseAppHost=false -p:DebugType=none`) of `src/MtgEngine.Tests`, built
from the code of `943c1e8` (the commit that adds this folder changes no code): engine 0.3.28 / Card DSL 0.21 (targets for triggered abilities: a triggered `attach` of a chosen target, chosen as the trigger is put on the stack (603.3d) and rechecked on resolution (608.2b); selector `stats` evaluated; v0.6–v0.20 files keep their verdicts; the smoke stage gives a flier's becomes-blocked/is-dealt-damage trigger a reach blocker, and counts a 603.3d removal as triggered). Run it with the **.NET 8 runtime** (`Microsoft.NETCore.App` 8.0.x):
`dotnet MtgEngine.Tests.dll check-card <file.json>`. It prints a JSON report and exits **0** when every card passes, **2** when at least one card is unsupported
(the reason names the construct) and none fails, **1** when any card fails or the file cannot be read. It reads no file but
its argument, never the network or the clock (I1; its stage cards are built in). Verify the files with `sha256sum -c
SHA256SUMS`. A second publish from clean Release outputs in the same environment (.NET SDK 8.0.134) was byte-identical; reproducibility elsewhere is not verified.
