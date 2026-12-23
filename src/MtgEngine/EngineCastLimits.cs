using System;
using System.Collections.Generic;
using System.Linq;

namespace MtgEngine;

/// <summary>0.3.42 (v0.28, walkthrough §4; 101.2, 601.3): "can't cast" rules. One function, <see cref="CastProhibited"/>, read by
/// the priority action list (a forbidden cast is never offered) and by every cast submit (a forbidden cast is rejected, I15).
/// Abilities and land plays are untouched.</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablation (0.3.42): cantCast statics ignored (Rule of Law's second spell is offered). Never set by engine code.</summary>
    internal static bool TestNoCastLimit { get; set; }
    /// <summary>TEST-ONLY ablation (0.3.42): "can't cast spells this turn" ignored (Silence does nothing). Never set by engine code.</summary>
    internal static bool TestNoSilence { get; set; }

    /// <summary>Why <paramref name="player"/> can't cast a spell now, or null. 101.2: a "can't" wins over any permission to cast.
    /// Rule of Law counts every spell the player cast this turn (PlayerState.SpellsCastThisTurn), from any zone, countered or not.
    /// Change 2 of review 3e69875: a copy that is cast (707.12) would count, a copy put on the stack (707.10) doesn't; no card in the
    /// pool casts a copy, and the engine logs no SpellCastEvent for a copy, so only the second case exists today.</summary>
    internal string? CastProhibited(int player)
    {
        var pl = State.Players[player];
        if (pl.CantCastThisTurn && !TestNoSilence) return $"{pl.Name} can't cast spells this turn (101.2).";
        if (TestNoCastLimit) return null;
        foreach (var id in State.Battlefield)
        {
            if (!State.Objects.TryGetValue(id, out var o)) continue;
            foreach (var rs in EffectHooks.EffectiveRuleStatics(o, State, Cards))
                if (rs.Node == "cantCast" && rs.Player == "eachPlayer" && pl.SpellsCastThisTurn >= rs.N)
                    return $"{pl.Name} has cast {pl.SpellsCastThisTurn} spell{(pl.SpellsCastThisTurn == 1 ? "" : "s")} this turn and can't cast more than {rs.N} each turn: {Cards.Get(o.DefinitionId).Name} (101.2).";
        }
        return null;
    }

    /// <summary>TEST-ONLY ablation (E8a row 7): castAsThoughFlash statics ignored.</summary>
    internal static bool TestNoCastAsThoughFlash;
    /// <summary>E8a row 7 (601.3b, 702.8a): a permanent <paramref name="player"/> controls lets them cast this spell as though it had
    /// flash. Asked by CanCastNow alone, which the offer list and every cast submit read; <paramref name="def"/> is what is being cast.</summary>
    private bool CastAsThoughFlash(int player, CardDefinition def)
    {
        if (TestNoCastAsThoughFlash || def.IsLand) return false;
        foreach (var id in State.Battlefield)
            if (State.Objects.TryGetValue(id, out var o) && Ctl(o, StoredCtl.Conditions) == player
                && EffectHooks.EffectiveRuleStatics(o, State, Cards).Any(rs => rs.Node == "castAsThoughFlash" && SpellMatches(rs.Spells!, def, player))) return true;
        return false;
    }

    /// <summary>0.3.42 (§8; 402.2, 514.1): the player's maximum hand size: seven, or none (null) while they control a permanent with
    /// noMaximumHandSize (Reliquary Tower; "you" is the source's derived controller, I23).</summary>
    internal int? MaxHandSize(int player)
    {
        if (TestNoHandSizeRule) return 7;
        foreach (var id in State.Battlefield)
            if (State.Objects.TryGetValue(id, out var o) && Ctl(o, StoredCtl.Conditions) == player
                && EffectHooks.EffectiveRuleStatics(o, State, Cards).Any(rs => rs.Node == "noMaximumHandSize")) return null;
        return 7;
    }
    /// <summary>TEST-ONLY ablation (§8): cleanup ignores noMaximumHandSize.</summary>
    internal static bool TestNoHandSizeRule { get; set; }

    /// <summary>§4: Silence resolves: each opponent of its controller alive now can't cast spells this turn (the set is fixed now).</summary>
    private void ApplyCantCast(StackItem top)
    {
        foreach (var p in State.Players)
            if (p.IsAlive && p.Index != top.ControllerIndex)
                Append(new CastProhibitedEvent(0, p.Index, top.StackId));
    }
}
