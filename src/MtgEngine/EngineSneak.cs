// Sneak (0.3.77, schema v0.47, DECISIONS D114; ruling ENGINE-2026-12-25-monarch-sneak, rules 13 to 17; 702.190, 506.3, 508.4): Leonardo, Sewer Samurai.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MtgEngine;

/// <summary>The card field `sneak`: the mana part of the cost, on a creature card (manifest `v06.sneak`). The other part, an unblocked attacker returned to its owner's hand, is the keyword's own.</summary>
internal static class SneakField
{
    internal const string Name = "sneak", Since = DslVocabulary.Batch15Since, Refused = "sneak on a card that isn't a creature, on a card with an Adventure or faces, or with a cost other than plain mana symbols not implemented";
    internal static bool Fits(JsonElement card, JsonElement v)
        => v.ValueKind == JsonValueKind.String && Regex.IsMatch(v.GetString()!, CastWaysShape.ManaPattern)
           && card.TryGetProperty("types", out var ty) && ty.ValueKind == JsonValueKind.Array && ty.EnumerateArray().Any(t => t.ValueKind == JsonValueKind.String && t.GetString() == "Creature")
           && !NotBeside.Any(f => card.TryGetProperty(f, out _));
    internal static readonly string[] NotBeside = { "adventure", "faces" };
    internal static object Manifest => new Dictionary<string, object> { ["since"] = Since, ["type"] = "Creature", ["notBeside"] = NotBeside, ["manaPattern"] = CastWaysShape.ManaPattern };
}

/// <summary>What the creature returned for a sneak cost was attacking (702.190b), noted before it left.</summary>
public sealed record SneakTarget(int Player, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? PlaneswalkerId = null);

/// <summary>702.190b: the permanent the spell became joins the attack, then the rest of the resolution.</summary>
internal sealed record SneakInTail(SneakTarget Attacks, int SpellObjectId, ReplacementTail Inner) : ReplacementTail;

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (SneakTests): the creature attacks the first opponent whatever the returned one attacked; a blocked creature may be returned.</summary>
    [Flags] internal enum SneakAblation { None = 0, AttacksAnyone = 1, BlockedToo = 2 }
    internal static SneakAblation TestSneakAblation { get; set; }

    /// <summary>702.190a: the unblocked attackers this player could return now; empty at every other moment than their own declare blockers step (the blocks are declared before anyone has priority).
    /// One that entered attacking in that step counts (508.4d).</summary>
    private ImmutableArray<int> SneakOptions(int player)
        => State.Step != TurnStep.DeclareBlockers || State.ActivePlayer != player || State.Combat is not { } c ? ImmutableArray<int>.Empty
            : c.Attackers.Where(a => !a.RemovedFromCombat && (!a.WasBlocked || (TestSneakAblation & SneakAblation.BlockedToo) != 0)
                && State.Objects.TryGetValue(a.AttackerId, out var o) && o.Zone == Zone.Battlefield && Ctl(o, StoredCtl.Actions) == player).Select(a => a.AttackerId).OrderBy(id => id).ToImmutableArray();

    private bool SneakNow(int player, CardDefinition def) => def.SneakCost != null && !SneakOptions(player).IsEmpty;
    /// <summary>307.1, 702.8, 702.190a: the player may begin to cast this now, by some way.</summary>
    private bool MayCastNow(int player, CardDefinition def) => def.Id != HiddenDefinitionId && (CanCastNow(player, def) || SneakNow(player, def)); // D128: a blank card in an imagined game

    /// <summary>The permanents one of which this way of casting spends besides mana (tapped for flashback, returned for sneak), or null when it spends none.</summary>
    private ImmutableArray<int>? WayPermanents(int player, CardDefinition def, string? way)
        => way == Ways.Flashback && def.Flashback?.Tap != null ? TapCostOptions(player, def) : way == Ways.Sneak ? SneakOptions(player) : null;
    /// <summary>A permanent tapped as the cost can't make mana too; a returned one can, before it goes (601.2g).</summary>
    private static int? NoManaFrom(string? way, int? id) => way == Ways.Sneak ? null : id;

    /// <summary>601.2h: the returned creature, once, with what it attacked kept for the spell.</summary>
    private bool PaySneak(CastPayTail t, int id)
    {
        var a = State.Combat!.Attackers.First(x => x.AttackerId == id);
        MoveZone(id, Zone.Hand, null, "returned (sneak cost)", tail: t with { Choices = (t.Choices ?? new CastChoices()) with { Sneak = new SneakTarget(a.DefenderPlayerIndex, a.PlaneswalkerId) } });
        return !Paused();
    }

    /// <summary>508.4, 508.4a: an object that entered attacking: a player still in the game, or a planeswalker still there under a defending player. Otherwise it isn't attacking. Never declared, so nothing
    /// that looks at declared attackers sees it.</summary>
    private void JoinAttack(int id, SneakTarget what)
    {
        if (State.Combat == null || !State.Objects.TryGetValue(id, out var o) || o.Zone != Zone.Battlefield || !IsCreature(o)) return;
        int player = what.Player;
        if ((TestSneakAblation & SneakAblation.AttacksAnyone) != 0) what = new SneakTarget(player = State.Players.First(p => p.IsAlive && p.Index != Ctl(o)).Index);
        if (what.PlaneswalkerId is int w)
        {
            if (!State.Objects.TryGetValue(w, out var pw) || pw.Zone != Zone.Battlefield || !Planeswalkers.Is(pw, State, Cards)) return;
            player = Ctl(pw);
        }
        if (!State.Players[player].IsAlive || player == State.ActivePlayer) return;
        Append(new AttackerAddedEvent(0, id, player) { PlaneswalkerId = what.PlaneswalkerId });
    }
}
