using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>0.3.53 (v0.36, ruling ENGINE-2026-12-23-e7a, D87): triggers and abilities that do one more thing. Attaching with the object the
/// trigger saw (as host, Hero's Blade; as attachment, Hammer of Nazahn); the permanents of an activated group effect; the ablation seams.</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (BatchE7aTests): "its controller may" asks the spell's controller; a gone creature is still asked about;
    /// the source goes to the chosen target; a listed effect reads the trigger object, not the target; "another" ignores the source; an activated group is every permanent.</summary>
    [Flags] internal enum E7aAblation { None = 0, CasterChooses = 1, AskGoneAttach = 2, WrongAttachment = 4,
        TargetReadsTrigger = 8, AnotherIsAny = 32, GroupIsEverything = 64 }
    internal E7aAblation TestE7aAblation { get; set; }

    private static bool AttachesTriggerObject(StackItem top) => top.Effect == CardEffect.AttachSourceTo && top.Pump is { Effect: CardEffect.AttachSourceTo, Word: "triggerObject" };

    /// <summary>The Equipment and the host of a trigger-object attach, if both are still those permanents (400.7). No target: the source
    /// goes to the trigger object. A target: the trigger object goes to the target (rechecked by the caller, 608.2b).</summary>
    private (GameObject Equipment, GameObject Host)? TriggerObjectAttachPair(StackItem top)
    {
        bool OnBf(int id, out GameObject o) => State.Objects.TryGetValue(id, out o!) && o.Zone == Zone.Battlefield;
        if (top.Pump?.TriggerObject is not int tid) return null;
        int eqId = top.TargetSpec == null || (TestE7aAblation & E7aAblation.WrongAttachment) != 0 ? top.SourceObjectId : tid;
        int hostId = top.TargetSpec == null ? tid : top.Targets.IsDefaultOrEmpty ? -1 : top.Targets[0].Id;
        return OnBf(eqId, out var eq) && OnBf(hostId, out var host) ? (eq, host) : null;
    }

    /// <summary>701.3b, 301.5c: can the attach be made now? If not, the player isn't asked and nothing moves.</summary>
    private bool TriggerObjectAttachPossible(StackItem top)
        => (TestE7aAblation & E7aAblation.AskGoneAttach) != 0 || (TriggerObjectAttachPair(top) is { } p && ResolveAttach(p.Equipment.Id, p.Host, top.StackId, probe: true));

    private void ResolveTriggerObjectAttach(StackItem top)
    {
        if (TriggerObjectAttachPair(top) is { } p) ResolveAttach(p.Equipment.Id, p.Host, top.StackId);
    }

    /// <summary>608.2f, 611.2c: the permanents matching a group selector now, battlefield order, through the characteristics view (I21).</summary>
    private List<int> GroupNow(AbilityRun run, string selector)
    {
        var sel = EffectHooks.ParseSelectorCached(selector);
        var ctx = new SelectorContext(run.SourceId, run.Controller); bool full = Selectors.ReadsMore(sel);
        return State.Battlefield.Where(id => State.Objects.TryGetValue(id, out var o) && ((TestE7aAblation & E7aAblation.GroupIsEverything) != 0 || Selectors.Matches(sel, Amounts.PermanentCandidate(o, State, Cards, full: full), ctx))).ToList();
    }
}
