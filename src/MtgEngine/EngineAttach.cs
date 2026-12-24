using System.Linq;
// Slice AE (0.3.5): attachment state for Equipment (CR 301.5, 701.3, 702.6, 704.5n, 613.7e).
// Walkthrough: docs/walkthroughs/2026-11-20-ae-artifacts-equipment.md (approved, ruling f6ebf39).
//
// I20: AttachedEvent is appended only by AttachObject / UnattachObject below; attach legality is decided only by LegalEquipHost
// (equip resolution and 704.5n); GameObject.AttachedTo is read only through EffectHooks.HostOf (plus the applier, serialization,
// ValidateState). The event is a direct append, never routed: no replacement can match "would attach" (I19 untouched).

namespace MtgEngine;

public sealed partial class GameEngine
{
    /// <summary>301.5, 301.5c, 701.3b: whether Equipment <paramref name="e"/> can be attached to <paramref name="h"/>. The host is a
    /// battlefield creature other than the Equipment; the Equipment still has the Equipment subtype and isn't a creature
    /// (reconfigure is out of AE). Derived reads are fine: this runs outside layer evaluation.</summary>
    private bool LegalEquipHost(GameObject e, GameObject h)
    {
        if (h.Zone != Zone.Battlefield || e.Zone != Zone.Battlefield || h.Id == e.Id) return false;
        var (ht, _) = EffectHooks.DerivedTypes(h, State, Cards);
        var (et, es) = EffectHooks.DerivedTypes(e, State, Cards);
        return ht.Contains("Creature") && es.Contains("Equipment") && EquipmentRules.AllowsHost(e, h, State, Cards) // D103: "can be attached only to ..."
            && (!et.Contains("Creature") || (TestAttachAblation & AttachAblation.CreatureEquipmentEquips) != 0) // 301.5c (0.3.33 ablation seam)
            // 0.3.36 (702.16d): a permanent with protection can't be equipped by Equipment with the stated quality (704.5n unattaches).
            && ((TestProtectionAblation & ProtectionAblation.IgnoreAttach) != 0
                || !EffectHooks.ProtectedFrom(EffectHooks.ProtectionsOf(h, State, Cards), EffectHooks.EffectiveColors(e, State, Cards)));
    }

    /// <summary>701.3a: attach (a new timestamp, 613.7e, is set by the applier). Callers have checked legality and 701.3b.</summary>
    private void AttachObject(GameObject attachment, GameObject host, string reason, int? causeStackId)
        => Append(new AttachedEvent(0, attachment.Id, EffectHooks.HostOf(attachment, State) is { } old ? new Target(TargetType.Permanent, old.Id) : null,
            new Target(TargetType.Permanent, host.Id), reason, causeStackId));

    // map: effect unattach
    /// <summary>701.3c-d: unattach from the live host (704.5n). No event for a host that left: 701.3d already unattached it.</summary>
    private void UnattachObject(GameObject attachment, string reason)
    {
        if (EffectHooks.HostOf(attachment, State) is not { } old) return;
        Append(new AttachedEvent(0, attachment.Id, new Target(TargetType.Permanent, old.Id), null, reason, null));
    }

    /// <summary>704.5n (S0 read): battlefield Equipment attached to a permanent it can't legally equip, in battlefield order.</summary>
    private System.Collections.Generic.List<int> IllegalAttachments()
        => State.Battlefield.Where(id => State.Objects.TryGetValue(id, out var o) && EffectHooks.HostOf(o, State) is { } h
                                           && !Auras.IsAura(o, State, Cards) // an illegal Aura goes to the graveyard instead (704.5m, StrandedAuras)
                                           && (TestAttachAblation & AttachAblation.NoSba704_5n) == 0 && !LegalEquipHost(o, h)).ToList();

    // map: keyword equip
    /// <summary>Equip resolution (702.6a; walkthrough §4.2). The target was rechecked by the caller (608.2b). Source gone (same
    /// object id): nothing. Already attached to the target: nothing, no new timestamp (701.3b). Illegal: doesn't move (701.3b).</summary>
    /// 0.3.53 (E7a; 608.2d): <paramref name="probe"/> only answers whether the attach would happen, so an impossible one isn't offered.
    private bool ResolveAttach(int sourceObjectId, GameObject target, int stackId, bool probe = false)
    {
        if (!State.Objects.TryGetValue(sourceObjectId, out var src) || src.Zone != Zone.Battlefield) return false;
        if (EffectHooks.HostOf(src, State)?.Id == target.Id && (TestAttachAblation & AttachAblation.ReattachSameHost) == 0) return false;
        if (!LegalEquipHost(src, target)) return false;
        if (!probe) AttachObject(src, target, "equip", stackId);
        return true;
    }

    /// <summary>Test seams (internal, like TestSbaAblation): each removes one load-bearing AE rule for its ablation.</summary>
    [System.Flags]
    internal enum AttachAblation { None = 0, NoSba704_5n = 1, ReattachSameHost = 2, NoEquipTargetRecheck = 4, CreatureEquipmentEquips = 8 }
    internal AttachAblation TestAttachAblation { get; set; }
}
