namespace MtgEngine;

/// <summary>E8a (ruling ENGINE-2026-12-23-e8a-storied-statics).</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablation (row 8): additional land plays ignored. Never set by engine code.</summary>
    internal static bool TestNoExtraLands { get; set; }

    /// <summary>Row 8 (305.2, 305.2a-b): the one reader of "how many lands may this player play this turn": one, plus what was granted.
    /// Used by the offer list and by the play check.</summary>
    internal static bool HasLandPlayLeft(PlayerState p) => p.LandsPlayedThisTurn < 1 + (TestNoExtraLands ? 0 : p.ExtraLandsThisTurn);
}
