using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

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
    private bool GraveyardCastAllowed(int cardId, int player) => GraveyardPermission(cardId, player) || GraveyardStaticAllows(cardId, player);
    private bool GraveyardPermission(int cardId, int player)
        => State.Objects.TryGetValue(cardId, out var o) && o.Zone == Zone.Graveyard
           && (State.PlayPermissions?.Any(p => p.ObjectId == cardId && p.Player == player && p.FromGraveyard) ?? false);

    /// <summary>D113 (601.3): "during your turn, you may cast creature spells with power or toughness 1 or less from your graveyard": read afresh, nothing is granted.</summary>
    private bool GraveyardStaticAllows(int cardId, int player) => Cards.AnyCastFromGraveyard && State.ActivePlayer == player && StaticAllows(cardId, player); // the first two are asked for every card, without a closure
    private bool StaticAllows(int cardId, int player)
        => State.Objects.TryGetValue(cardId, out var o) && o.Zone == Zone.Graveyard && State.Players[player].Graveyard.Contains(cardId)
           && Cards.TryGet(o.DefinitionId, out var d) && d is { IsLand: false } && HasRule(player, rs => rs.Node == GraveyardStatic.Node && SpellMatches(rs.Spells!, d, player));

    /// <summary>D113 (614.12): the counter a spell's permanent enters with, read from the stack at the move and again at the resume of a paused one (I18).</summary>
    private GameObject WithCastCounter(GameObject entering, GameObject old)
    {
        if (old.Zone != Zone.Stack || entering.Zone != Zone.Battlefield) return entering;
        foreach (var s in State.Stack)
            if (s.Kind == StackItemKind.Spell && s.SourceObjectId == old.Id && s.Choices?.EntersWith is { } c) return NamedCounters.Set(entering, c, Numbers.Add(NamedCounters.CountOf(entering, c), 1));
        return entering;
    }

    /// <summary>The CastSpell offers for the player's graveyard permissions (never a land: cast only).</summary>
    private void AddGraveyardCastOffers(int pi, ImmutableArray<AvailableAction>.Builder avail)
    {
        // the cards a permission names, then those with flashback (702.34a), each once
        foreach (int id in (State.PlayPermissions ?? ImmutableList<PlayPermission>.Empty).Where(p => p.Player == pi && p.FromGraveyard && GraveyardCastAllowed(p.ObjectId, pi)).Select(p => p.ObjectId)
            .Concat(State.Players[pi].Graveyard.Where(g => FlashbackOf(g, pi) != null || GraveyardStaticAllows(g, pi))).Distinct().ToList())
        {
            if (!State.Objects.TryGetValue(id, out var go) || !Cards.TryGet(go.DefinitionId, out var gdef) || gdef == null
                || gdef.IsLand || !CastableNow(pi, gdef, id) || !SpellDiscardPayable(pi, gdef, id)) continue; // 0.3.48 (D83)
            avail.Add(new AvailableAction(PriorityActionType.CastSpell, id, gdef.Id) { TargetsRequired = gdef.TargetsRequired });
        }
    }
}

/// <summary>D113: the static `castFromGraveyard`, judged by the loader and the checker (manifest `v06.graveyardStatic`): beside `castFromTop`, with "during your turn" and the finality counter as part of
/// its form. `finality` is placed by nothing else, so it stays refused as a counter name.</summary>
internal static class GraveyardStatic
{
    internal const string Node = "castFromGraveyard", Since = DslVocabulary.Batch15Since, Counter = ReplacementEngine.Finality, During = "during", With = "withCounter", YourTurn = "yourTurn";
    internal static readonly string[] Without = { "affected", "while", "zone" };
    internal static string Refused => $"{Node}: `spells` (of: spell) cast from `you`r graveyard {During} {YourTurn} {With} {Counter}, for as long as its source remains, without affected, while or zone, only";
    internal static RuleStaticDef? Of(JsonElement a)
    {
        string Str(string f) => a.TryGetProperty(f, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()! : "";
        return Str("players") == "you" && Str("duration") == "whileSourceRemains" && Str(During) == YourTurn && Str(With) == Counter && !Without.Append("target").Append("whileV06").Any(f => a.TryGetProperty(f, out _))
            && a.TryGetProperty("spells", out var s) && s.ValueKind == JsonValueKind.Object && Selectors.Parse(s).Of == "spell" ? new RuleStaticDef(Node, null, "you", Spells: s.GetRawText()) : null;
    }
}
