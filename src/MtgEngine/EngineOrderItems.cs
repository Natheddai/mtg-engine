using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>PlayerApi 1.24.0 (closes A-4): one thing a player puts in order (603.3b triggers, 616.1 replacement effects): its id as in the request, the
/// source card's name, the ability's text (Describe's wording, not promised word for word) and what set it off (a trigger) or what it would change (a
/// replacement), null where the engine doesn't know. Nothing hidden from the player who is asked is named.</summary>
public sealed record OrderItem(int Id, string SourceName, string Text, string? Cause);

/// <summary>Which printed or granted triggered ability a queued trigger is: the definition that holds it and its place there.</summary>
public sealed record TriggerRef(string DefinitionId, int Index,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool Granted = false);

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (OrderItemTests): name hidden cards; drop what set a trigger off; match a trigger by its effect only.</summary>
    [Flags] internal enum OrderItemAblation { None = 0, NameHidden = 1, NoCause = 2, NoAbilityRef = 4 }
    internal static OrderItemAblation TestOrderItemAblation { get; set; }

    private const string HiddenCard = "a hidden card";

    /// <summary>Whether seat <paramref name="seat"/> may be told what object <paramref name="id"/> is: gone objects are read from their logged move.</summary>
    private bool MayName(int seat, int id)
    {
        if ((TestOrderItemAblation & OrderItemAblation.NameHidden) != 0) return true;
        if (State.Objects.TryGetValue(id, out var o)) return VisibleTo(seat, id) || o.OwnerIndex == seat; // its owner may know it (A-3)
        for (int k = _log.Count - 1; k >= 0; k--)
            switch (_log[k])
            {
                case ObjectMovedZoneEvent m when m.OldObjectId == id: return HiddenLink(m.NewObject.Id) is { } face ? MayLook(face, seat) : Public(m.FromZone) || Public(m.NewObject.Zone) || m.NewObject.OwnerIndex == seat;
                case CardDrawnEvent d when d.OldObjectId == id: return false;
            }
        return true; // it ceased to exist where everyone saw it (a token, a copy)
        static bool Public(Zone z) => z is Zone.Battlefield or Zone.Stack or Zone.Graveyard or Zone.Exile or Zone.Command;
    }

    private string DefName(string defId) => Cards.TryGet(defId, out var d) && d != null ? d.Name : defId;

    /// <summary>The name seat <paramref name="seat"/> knows an object by: what it is now (a copy's name included), else what it last was.</summary>
    private string NameFor(int seat, int id)
    {
        if (!MayName(seat, id)) return HiddenCard;
        if (State.Objects.TryGetValue(id, out var o)) return EffectHooks.TryEffectiveDef(o, State, Cards, out var d) && d != null ? d.Name : DefName(o.DefinitionId);
        return LastKnownFromLog(id) is { } lk ? DefName(lk.DefinitionId) : "something";
    }

    /// <summary>"Goblin (3) and Grizzly Bears".</summary>
    private string NamesFor(int seat, IEnumerable<int> ids)
    {
        var parts = ids.Distinct().Select(i => NameFor(seat, i)).GroupBy(n => n).Select(g => g.Count() == 1 ? g.Key : $"{g.Key} ({g.Count()})").ToList();
        return parts.Count switch { 0 => "something", 1 => parts[0], _ => string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1] };
    }

    // ------------------------------------------------------------------ triggers (603.3b)
    /// <summary>The items of a TriggerOrderRequest, in its order. A preview asks nobody, so it builds none.</summary>
    private ImmutableArray<OrderItem>? TriggerItems(int seat, ImmutableArray<QueuedTrigger> mine)
        => IsSandbox ? null : mine.Select(q => TriggerItem(seat, q)).ToImmutableArray();

    internal OrderItem TriggerItem(int seat, QueuedTrigger q)
    {
        var (def, t) = TriggerOf(q);
        bool named = !State.Objects.ContainsKey(q.SourceObjectId) || MayName(seat, q.SourceObjectId);
        string? cause = (TestOrderItemAblation & OrderItemAblation.NoCause) != 0 ? null : TriggerCause(seat, q, t);
        if (!named) return new OrderItem(q.TriggerId, HiddenCard, "An ability of a hidden card.", cause);
        // A copy's trigger is the copied card's (707.2); a granted one belongs to the permanent that has it (113.10).
        string name = def != null && q.Ability?.Granted != true ? def.Name
            : State.Objects.ContainsKey(q.SourceObjectId) ? NameFor(seat, q.SourceObjectId) : DefName(q.DefinitionId);
        return new OrderItem(q.TriggerId, name, TriggerItemText(q, name, def, t), cause);
    }

    /// <summary>The definition and the ability a queued trigger is. An older log's trigger names none: the only one of its card with that effect, or null.</summary>
    private (CardDefinition? Def, TriggerDef? Trigger) TriggerOf(QueuedTrigger q)
    {
        if (q.Ability is { } r && (TestOrderItemAblation & OrderItemAblation.NoAbilityRef) == 0 && Cards.TryGet(r.DefinitionId, out var rd) && rd != null)
        {
            if (r.Granted) return rd.GrantedAbilities is { } gl && r.Index < gl.Count ? (rd, gl[r.Index].Trigger) : (null, null);
            return rd.Triggers is { } tl && r.Index < tl.Count ? (rd, tl[r.Index]) : (null, null);
        }
        if (!Cards.TryGet(q.DefinitionId, out var d) || d == null) return (null, null);
        if (q.Ability == null && !q.FromDelayed) return (d, null); // ward, "when you do": no ability of their own on the card
        var fits = (d.Triggers ?? new List<TriggerDef>()).Where(x => x.Effect == q.Effect && x.TargetSpec == q.TargetSpec && (!q.FromDelayed || x.DelayedUntilStep != null)).ToList();
        return (d, fits.Count == 1 || fits.Count > 1 && (TestOrderItemAblation & OrderItemAblation.NoAbilityRef) != 0 ? fits[0] : null);
    }

    private string TriggerItemText(QueuedTrigger q, string name, CardDefinition? def, TriggerDef? t)
    {
        if (q.DefinitionId == Monarch.DefId) return Monarch.TextOf(q.Effect); // D112
        string text = Describe.Marker;
        if (def != null && t != null) text = Describe.TriggerText(def with { Name = name }, t, Cards);
        else if (q.FromDelayed && q.Effect is CardEffect.SacrificeMade or CardEffect.ExileMade) return $"{(q.Effect == CardEffect.ExileMade ? "Exile" : "Sacrifice")} {NameFor(q.Controller, q.EffectValue)}."; // D104: tokens are public
        else if (q.FromDelayed && q.Effect == CardEffect.DelayedDamage) // 603.7a (D99): the sentence alone, not the card that made it
            text = $"At the beginning of your next end step, {name} deals {q.Amount?.Times ?? 1} damage to each opponent for each of those cards that are still exiled.";
        else if (WardCost(q) is { } cost) text = $"Ward {cost}."; // 702.21a
        else if (RiderOf(q, name) is { } rider) text = rider; // 603.7a (D103)
        else if (q.Pump is { } p && !q.FromDelayed && Describe.EffectText(p, name, Cards, q.TargetSpec is { } spec ? BoundSpec(spec, q.SourceObjectId) : null) is { } what) text = $"When you do, {what}."; // 603.12
        if (!text.Contains(Describe.Marker, StringComparison.Ordinal)) return text;
        string whole = Cards.TryGet(q.DefinitionId, out var d) && d != null ? Describe.Card(d, Cards) : "";
        return whole.Length > 0 ? whole : q.TriggerName; // the whole card rather than nothing
    }

    /// <summary>702.21a: the cost of the ward ability this trigger is, or null.</summary>
    private static string? WardCost(QueuedTrigger q)
        => q.Ability == null && q.Pump is { Effect: CardEffect.EffectList, List: { Length: 1 } l } && l[0] is { Effect: CardEffect.CounterStackItem, Unless.Mana: { } cost } ? cost : null;

    /// <summary>106.6a, 603.7a (D97): the "when that mana is spent" sentence this trigger is, or null: it cites a cast, and the card has a rider with these effects.</summary>
    private string? RiderOf(QueuedTrigger q, string name)
    {
        if (q.Ability != null || q.FromDelayed || EventAt(q.TriggeringEventSeq) is not SpellCastEvent || !Cards.TryGet(q.DefinitionId, out var d) || d == null) return null;
        string? does = q.Pump is { } p ? Describe.EffectText(p, name, Cards, null) : null;
        return (d.Activated ?? new List<ActivatedDef>()).SelectMany(a => a.Effects)
            .Where(e => e.RiderEffect is { } r && Describe.EffectText(r, name, Cards, null) == does).Select(e => Describe.RiderText(e, name, Cards)).FirstOrDefault(x => x != null);
    }

    /// <summary>The logged event with this Seq, or null.</summary>
    private GameEvent? EventAt(int seq)
    {
        if (seq >= 0 && seq < _log.Count && _log[seq].Seq == seq) return _log[seq]; // I16
        for (int k = _log.Count - 1; k >= 0 && _log[k].Seq >= seq; k--) if (_log[k].Seq == seq) return _log[k];
        return null;
    }

    /// <summary>What set a trigger off, in the past tense, from the event it cites (603.2) and the objects it saw; null where that says nothing.</summary>
    private string? TriggerCause(int seat, QueuedTrigger q, TriggerDef? t)
    {
        GameEvent? ev = EventAt(q.TriggeringEventSeq);
        string P(int p) => State.Players[p].Name;
        var ids = q.Cause is { IsDefaultOrEmpty: false } c ? c : ImmutableArray.Create(q.SourceObjectId);
        string Seen() => NamesFor(seat, ids);
        bool target = t?.On(TriggerEvent.BecomesTarget) == true || t == null && WardCost(q) != null; // ward (702.21a); any other trigger that cites a cast was set off by the cast (D103)
        if (target)
        {
            string? by = ev switch
            {
                SpellCastEvent s => DefName(s.DefinitionId),
                SpellCopiedEvent s => $"a copy of {DefName(s.Copy.DefinitionId)}",
                AbilityActivatedEvent a => $"an ability of {DefName(a.Item.DefinitionId)}",
                AbilityCopiedEvent a => $"a copy of an ability of {DefName(a.Item.DefinitionId)}",
                TargetsChangedEvent => "a spell or ability given new targets",
                TriggerPlacedEvent a => $"an ability of {DefName(a.DefinitionId)}",
                _ => null,
            };
            return by == null ? null : $"{Seen()} became the target of {by}";
        }
        switch (ev)
        {
            case TokenCreatedEvent tc: return $"{(q.Cause == null ? NameFor(seat, tc.Token.Id) : Seen())} entered";
            case ObjectMovedZoneEvent mv:
                string who = q.Cause == null ? NameFor(seat, mv.NewObject.Zone == Zone.Battlefield ? mv.NewObject.Id : mv.OldObjectId) : Seen();
                return mv.NewObject.Zone == Zone.Battlefield ? $"{who} entered"
                    : mv.FromZone == Zone.Battlefield ? mv.NewObject.Zone == Zone.Graveyard && mv.LastKnown.Types?.Contains("Creature") == true ? $"{who} died" : $"{who} left the battlefield"
                    : mv.FromZone == Zone.Graveyard ? $"{who} left the graveyard" : null;
            case CounterChangedEvent { Kind: Sagas.Counter }: return $"{NameFor(seat, q.SourceObjectId)} got a lore counter"; // D118
            case CardDrawnEvent dw: return $"{P(dw.PlayerIndex)} drew a card"; // never which card
            case StepAdvancedEvent st:
                string? step = st.NewStep switch { TurnStep.Upkeep => "upkeep", TurnStep.End => "end step", TurnStep.Main1 or TurnStep.Main2 => "main phase", TurnStep.BeginningOfCombat => "combat", TurnStep.EndOfCombat => "end of combat", _ => null };
                return step == null ? null : $"{P(State.ActivePlayer)}'s {step} began";
            case AttackersDeclaredEvent at:
                var att = at.Assignments.Where(a => ids.Contains(a.AttackerId)).ToList();
                if (att.Count == 0) return $"{P(at.AttackingPlayer)} attacked";
                var whom = att.Select(a => (a.DefenderPlayerIndex, a.PlaneswalkerId)).Distinct().ToList();
                return $"{NamesFor(seat, att.Select(a => a.AttackerId))} attacked {(whom.Count > 1 ? $"{whom.Count} {(whom.All(w => w.PlaneswalkerId == null) ? "players" : "players and planeswalkers")}" : whom[0].PlaneswalkerId is int pw ? NameFor(seat, pw) : P(whom[0].DefenderPlayerIndex))}"; // D107
            case BlockersDeclaredEvent bl:
                var blocked = bl.Assignments.Where(b => ids.Contains(b.BlockerId)).Select(b => b.AttackerId).ToList();
                if (blocked.Count > 0) return $"{Seen()} blocked {NamesFor(seat, blocked)}";
                var by = bl.Assignments.Where(b => ids.Contains(b.AttackerId)).Select(b => b.BlockerId).ToList();
                return by.Count > 0 ? $"{Seen()} was blocked by {NamesFor(seat, by)}" : t?.On(TriggerEvent.AttacksUnblocked) == true ? $"{Seen()} wasn't blocked" : null;
            case DamageDealtEvent dd:
                if (t?.On(TriggerEvent.GainsLife) == true) return $"{P(dd.SourceController)} gained life";
                if (dd.RecipientObjectId is int rid && t?.On(TriggerEvent.IsDealtDamage) == true) return $"{NameFor(seat, rid)} was dealt damage";
                return $"{(q.Cause == null ? NameFor(seat, dd.SourceObjectId) : Seen())} dealt damage to {(dd.RecipientPlayerIndex is int rp ? P(rp) : dd.RecipientObjectId is int ro ? NameFor(seat, ro) : "something")}";
            case LifeChangedEvent lc: return t?.On(TriggerEvent.GainsLife) == true ? $"{P(lc.PlayerIndex)} gained life" : null;
            case SpellCastEvent sc: return $"{P(sc.Controller)} cast {DefName(sc.DefinitionId)}";
            case SpellCopiedEvent cp: return $"{P(cp.Controller)} copied {DefName(cp.Copy.DefinitionId)}";
            case ObjectTappedEvent { Tapped: true } tp: return $"{NameFor(seat, tp.ObjectId)} became tapped";
            case DiceRolledEvent dr: return $"{P(dr.PlayerIndex)} rolled {string.Join(", ", dr.Results)}{(dr.Added is int more ? $" {(more < 0 ? "-" : "+")} {Math.Abs((long)more)}" : "")}{(dr.Ignored is { } gone ? $" (ignored: {string.Join(", ", gone)})" : "")}";
            default: return null;
        }
    }

    // ------------------------------------------------------------------ replacement effects (616.1)
    /// <summary>The items of a ReplacementOrderRequest, in its order, for the event as proposed.</summary>
    private ImmutableArray<OrderItem>? ReplacementItems(int seat, ImmutableArray<int> ids, GameEvent proposed, IReadOnlyList<ReplacementEntry>? entries = null)
    {
        if (IsSandbox) return null;
        string what = ProposedFor(seat, proposed);
        return ids.Select(id => entries?.FirstOrDefault(e => e.Id == id) is { } e ? ReplacementItem(seat, e, what)
            : EntryById(id, proposed) is { } found ? ReplacementItem(seat, found, what) : new OrderItem(id, "something", Describe.Marker, what)).ToImmutableArray();
    }

    /// <summary>A candidate by its id: stored, made by protection for this damage, or (a batch member looking back, 704.3) from the fact that created it.</summary>
    private ReplacementEntry? EntryById(int id, GameEvent proposed)
        => State.ReplacementEffects.FirstOrDefault(e => e.Id == id)
            ?? ReplacementEngine.RulesEntries(proposed, State, Cards).FirstOrDefault(e => e.Id == id)
            ?? _log.OfType<ReplacementCreatedEvent>().LastOrDefault(e => e.Effect.Id == id)?.Effect;

    internal OrderItem ReplacementItem(int seat, ReplacementEntry e, string? what)
    {
        // O-37: an entry can stand for a card still in a hidden zone. Its owner may know it (A-3); no one else is told, nor what it does.
        if (State.Objects.ContainsKey(e.SourceObjectId) && !MayName(seat, e.SourceObjectId)) return new OrderItem(e.Id, HiddenCard, "An ability of a hidden card.", what);
        bool ownCard = e.ReplacesEvent == ReplacementEngine.CommanderReturnKind || ReplacementEngine.DecodeSelfEntryId(e.Id) is { AbilityIndex: ReplacementEngine.ProtectionIndex or ReplacementEngine.FinalityIndex };
        string name = ownCard && State.Objects.ContainsKey(e.SourceObjectId) ? NameFor(seat, e.SourceObjectId) : DefName(e.SourceDefId);
        return new OrderItem(e.Id, name, ReplacementItemText(e, name), what);
    }

    private string ReplacementItemText(ReplacementEntry e, string name)
    {
        if (e.ReplacesEvent == ReplacementEngine.CommanderReturnKind) return $"You may put {name} into the command zone instead (903.9b).";
        if (ReplacementEngine.DecodeSelfEntryId(e.Id) is { } self)
        {
            if (self.AbilityIndex == ReplacementEngine.ProtectionIndex) return $"Protection: prevent all of that damage to {name}.";
            if (self.AbilityIndex == ReplacementEngine.FinalityIndex) return $"Finality counter: exile {name} instead.";
            if (self.AbilityIndex == ReplacementEngine.LoweredFlagIndex) return $"{name} enters tapped.";
        }
        Cards.TryGet(e.SourceDefId, out var def);
        ReplacementDef? r = ReplacementEngine.EntryDefOf(e, Cards) ?? (def?.Replacements is not { } rs ? null
            : e.DefIndex is int di && di < rs.Count ? rs[di] : rs.FirstOrDefault(x => SameReplacement(x, e)));
        string text = def != null && r != null ? Describe.ReplacementText(def, r, Cards) : MadeAtResolution(e) ?? Describe.Marker;
        if (!text.Contains(Describe.Marker, StringComparison.Ordinal)) return text;
        string whole = def != null ? Describe.Card(def, Cards) : "";
        return whole.Length > 0 ? whole : text;
    }

    /// <summary>The stored entry and the printed ability say the same: two that do have the same text.</summary>
    private static bool SameReplacement(ReplacementDef r, ReplacementEntry e)
        => r.ReplacesEvent == e.ReplacesEvent && r.Scope == e.Scope && r.FromZone == e.FromZone && r.ToZone == e.ToZone && r.InsteadNode == e.InsteadNode && r.InsteadAmount == e.InsteadAmount
            && r.InsteadDoubles == e.InsteadDoubles && r.InsteadTarget == e.InsteadTarget && r.InsteadDestination == e.InsteadDestination && r.Duration == e.Duration && r.DamageScope == e.DamageScope
            && r.WhileControlsDef == e.WhileControlsDef && r.WhileRequiresCommander == e.WhileRequiresCommander && r.WhileTurn == e.WhileTurn && r.InsteadTokenId == e.InsteadTokenId && r.PreventAll == e.PreventAll;

    /// <summary>The shields a resolving ability or spell made (615.1a, 609.7): no line of the card is a replacement ability, so the entry itself is read.</summary>
    private string? MadeAtResolution(ReplacementEntry e)
    {
        if (e.ReplacesEvent != "damage" || e.ControllerIndex < 0) return null;
        string you = State.Players[e.ControllerIndex].Name, kind = e.DamageScope == "combat" ? "combat damage" : "damage";
        if (e.InsteadNode == "redirectDamage") return $"The {kind} is dealt to {(e.RedirectTo is int to ? NameFor(e.ControllerIndex, to) : "something else")} instead.";
        if (e.InsteadNode != "preventDamage") return null;
        if (e.SourceColor is { } col) return $"Prevent all {kind} that {Describe.ColorName(col)} sources would deal this turn.";
        if (e.PreventAll) return $"Prevent all {kind} that would be dealt to {you}{(e.RecipientSelector != null ? " and the permanents it names" : "")} this turn.";
        return $"Prevent the next {e.ShieldRemaining} {kind} this turn.";
    }

    /// <summary>What would happen, as seat <paramref name="seat"/> may know it: a drawn card is never named.</summary>
    private string ProposedFor(int seat, GameEvent proposed) => proposed switch
    {
        CardDrawnEvent dw => $"{State.Players[dw.PlayerIndex].Name} would draw a card",
        LifeChangedEvent lf => $"{State.Players[lf.PlayerIndex].Name} would {(lf.NewLife >= State.Players[lf.PlayerIndex].Life ? "gain" : "lose")} {Math.Abs(Numbers.Subtract(lf.NewLife, State.Players[lf.PlayerIndex].Life))} life",
        DamageDealtEvent dd => $"{NameFor(seat, dd.SourceObjectId)} would deal {dd.Amount} damage to {(dd.RecipientPlayerIndex is int p ? State.Players[p].Name : dd.RecipientObjectId is int o ? NameFor(seat, o) : "something")}",
        ObjectMovedZoneEvent mv when mv.NewObject.Zone == Zone.Battlefield => $"{NameFor(seat, mv.OldObjectId)} would enter",
        ObjectMovedZoneEvent mv when mv.FromZone == Zone.Battlefield && mv.NewObject.Zone == Zone.Graveyard => $"{NameFor(seat, mv.OldObjectId)} would {(mv.LastKnown.Types?.Contains("Creature") == true ? "die" : "be put into a graveyard")}",
        ObjectMovedZoneEvent mv => $"{NameFor(seat, mv.OldObjectId)} would go to {mv.NewObject.Zone switch { Zone.Exile => "exile", Zone.Command => "the command zone", Zone.Stack => "the stack", _ => "its owner's " + mv.NewObject.Zone.ToString().ToLowerInvariant() }}",
        _ => "an event",
    };
}
