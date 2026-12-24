using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>0.3.42 (v0.28, walkthrough 2026-12-17-batch4 §6; 601.3, 400.7, 514.2): "you may cast target enchantment card from your
/// graveyard this turn" (Norika). The trigger's chosen target is a card in its controller's graveyard (TargetType.Card, a printed
/// view: no layer applies outside the battlefield, so I21 holds); resolution grants a PlayPermission from the graveyard, cast only,
/// until end of turn. It ends when the card leaves the graveyard (the zone-move fold drops it) or at cleanup (PlayPermissionEnded).
/// The cast itself is the ordinary one: normal timing and costs, and "can't cast" (§4) applies.</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (Batch4GraveyardTests): NoGrant = resolution grants nothing; NoTurnEnd = cleanup leaves the
    /// permission in place.</summary>
    [System.Flags] internal enum GraveyardCastAblation { None = 0, NoGrant = 1, NoTurnEnd = 2 }
    internal static GraveyardCastAblation TestGraveyardCastAblation { get; set; }

    /// <summary>The printed characteristics of a card outside the battlefield (owner as its controller: "your graveyard").</summary>
    private CharView GraveyardCardView(GameObject o)
    {
        var d = Cards.Get(o.DefinitionId);
        var sups = new List<string>();
        if (d.IsBasicLand) sups.Add("Basic");
        if (d.IsLegendary) sups.Add("Legendary");
        return new CharView(o.OwnerIndex, d.Types ?? new List<string>(), d.Subtypes ?? new List<string>(), sups, o.IsToken, d.Name);
    }

    /// <summary>The cards in the controller's graveyard the selector matches ("from your graveyard": the loader requires
    /// controller you), in graveyard order.</summary>
    private ImmutableArray<TargetOption> GraveyardTargetOptions(Selector sel, int controller, int sourceId)
    {
        var b = ImmutableArray.CreateBuilder<TargetOption>();
        foreach (var id in State.Players[controller].Graveyard.Concat(State.Players.Where(p => p.IsAlive && p.Index != controller).SelectMany(p => p.Graveyard))) // your own first, as before
            if (GraveyardTargetLegal(sel, id, controller) && State.Objects.TryGetValue(id, out var o))
                b.Add(new TargetOption(TargetType.Card, id, $"{(Cards.TryGet(o.DefinitionId, out var d) && d != null ? d.Name : o.DefinitionId)} #{id} (graveyard)"));
        return b.ToImmutable();
    }

    /// <summary>Still that card (400.7: a new object is not), still in its owner's graveyard, owned by the controller, and matching.</summary>
    private bool GraveyardTargetLegal(Selector sel, int id, int controller)
        => State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Graveyard && o.OwnerIndex >= 0 // whose graveyard: the selector's `controller` (404.2: its owner's); none: anyone's (115.2)
           && State.Players[o.OwnerIndex].Graveyard.Contains(id)
           && Selectors.Matches(sel, new Candidate(CandidateKind.Card, id, GraveyardCardView(o)), new SelectorContext(-1, controller));

    /// <summary>The permission, if the target is still legal (checked just before by the 608.2b recheck).</summary>
    private void ResolveCastFromGraveyard(StackItem top)
    {
        if ((TestGraveyardCastAblation & GraveyardCastAblation.NoGrant) != 0 || top.Targets.IsEmpty) return;
        var t = top.Targets[0];
        if (t.Type != TargetType.Card || !State.Objects.TryGetValue(t.Id, out var o) || o.Zone != Zone.Graveyard) return;
        if (State.PlayPermissions?.Any(p => p.ObjectId == t.Id && p.Player == top.ControllerIndex && p.FromGraveyard) ?? false) return; // already may
        Append(new PlayPermissionGrantedEvent(0, t.Id, top.ControllerIndex, "601.3", FromGraveyard: true, UntilEndOfTurn: true));
    }

    /// <summary>The player may cast this graveyard card now (a permission of theirs for this object).</summary>
    private bool GraveyardCastAllowed(int cardId, int player)
        => State.Objects.TryGetValue(cardId, out var o) && o.Zone == Zone.Graveyard
           && (State.PlayPermissions?.Any(p => p.ObjectId == cardId && p.Player == player && p.FromGraveyard) ?? false);

    /// <summary>The CastSpell offers for the player's graveyard permissions (never a land: cast only).</summary>
    private void AddGraveyardCastOffers(int pi, ImmutableArray<AvailableAction>.Builder avail)
    {
        // the cards a permission names, then those with flashback (702.34a), each once
        foreach (int id in (State.PlayPermissions ?? ImmutableList<PlayPermission>.Empty).Where(p => p.Player == pi && p.FromGraveyard && GraveyardCastAllowed(p.ObjectId, pi)).Select(p => p.ObjectId)
            .Concat(State.Players[pi].Graveyard.Where(g => FlashbackOf(g, pi) != null)).Distinct().ToList())
        {
            if (!State.Objects.TryGetValue(id, out var go) || !Cards.TryGet(go.DefinitionId, out var gdef) || gdef == null
                || gdef.IsLand || !CastableNow(pi, gdef, id) || !SpellDiscardPayable(pi, gdef, id)) continue; // 0.3.48 (D83)
            avail.Add(new AvailableAction(PriorityActionType.CastSpell, id, gdef.Id) { TargetsRequired = gdef.TargetsRequired });
        }
    }
}
