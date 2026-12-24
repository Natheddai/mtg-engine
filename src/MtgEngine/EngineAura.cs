// Auras (0.3.64, CR 303.4, 702.5, 704.5m; ruling ENGINE-2026-12-24-auras, walkthrough notes/aura-walkthrough.md in mtg-reviewer, D98).
// The loader's half is AuraRules.cs.
//
// I20: an Aura's host is written by the move event that puts it onto the battlefield (Auras.WithHost, on the event's NewObject); nothing
// attaches it again. An Aura never becomes unattached and stays: it goes to the graveyard (704.5m), a move like any other (I5, I6).
// Whether a permanent may be enchanted is decided only by Auras.LegalHost; the host is read only through EffectHooks.HostOf.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;

namespace MtgEngine;

/// <summary>The rules of an Aura's host, pure: the cast, the entry pass and 704.5m read the same test.</summary>
internal static class Auras
{
    /// <summary>TEST-ONLY ablations. NoSba: 704.5m never looks. HostLostInPause: a resumed Aura spell forgets its target. HostKeptOnRedirect:
    /// an Aura put into another zone instead keeps its host. LiveHosts: an Aura may enchant a permanent entering with it. ShortHost: the
    /// enchant selector sees controller and types only ("basic land" matches no land).</summary>
    [Flags] internal enum Ablation { None = 0, NoSba = 1, HostLostInPause = 2, HostKeptOnRedirect = 4, LiveHosts = 8, ShortHost = 16, AnswersKept = 32, SeatOrder = 64 }
    internal static Ablation TestAblation { get; set; }
    internal static bool Off(Ablation a) => (TestAblation & a) != 0;

    /// <summary>303.4: the definition is an Aura's (the loader gives only Auras an enchant selector).</summary>
    internal static bool IsAura(CardDefinition? def) => def?.EnchantSelector != null;
    /// <summary>The permanent is an Aura now (707.2: a copy of an Aura is one).</summary>
    internal static bool IsAura(GameObject o, GameState state, CardDatabase cards)
        => EffectHooks.TryEffectiveDef(o, state, cards, out var def) && IsAura(def);

    /// <summary>303.4a, 303.4c-d, 702.16c: whether an Aura with <paramref name="def"/> and <paramref name="colors"/>, controlled by
    /// <paramref name="you"/>, may enchant <paramref name="host"/>: another permanent that matches its enchant ability and has no protection
    /// from it. Hexproof and shroud stop targets only (702.11b, 702.18a), so they are not read here.</summary>
    internal static bool LegalHost(int auraId, CardDefinition def, IEnumerable<string>? colors, int you, GameObject host, GameState state, CardDatabase cards)
    {
        if (def.EnchantSelector == null || host.Zone != Zone.Battlefield || host.Id == auraId) return false;
        return Selectors.Matches(EffectHooks.ParseSelectorCached(def.EnchantSelector), Candidate(host, state, cards), new SelectorContext(auraId, you))
            && !EffectHooks.ProtectedFrom(EffectHooks.ProtectionsOf(host, state, cards), colors ?? Array.Empty<string>());
    }

    internal static Candidate Candidate(GameObject host, GameState state, CardDatabase cards)
        => Off(Ablation.ShortHost) ? new Candidate(CandidateKind.Permanent, host.Id, new CharView(EffectHooks.DerivedController(host, state, cards), EffectHooks.DerivedTypes(host, state, cards).types))
            : Amounts.PermanentCandidate(host, state, cards);

    /// <summary>I20: the one place an entering Aura's host is written (or, null, taken off again).</summary>
    internal static GameObject WithHost(GameObject n, int? hostId) => n with { AttachedTo = hostId is int h ? new Target(TargetType.Permanent, h) : null };

    /// <summary>303.4f-g: the last step of a move's replacement pass, once the object's zone and definition are settled (614.12). An Aura put
    /// onto the battlefield without being cast enchants what the player it enters under chooses, among the permanents legal on the
    /// battlefield before the event (<paramref name="state"/>); with nothing to enchant it stays where it is and nothing happens. An Aura
    /// spell keeps its target; if that is gone, or a permanent spell became a copy of an Aura with nothing to enchant, it goes to the
    /// graveyard. An answer no longer legal is asked again.</summary>
    internal static ReplacementOutcome Entry(ReplacementOutcome done, GameState state, CardDatabase cards, EntryContext? entry, EntryPass ep,
        Func<GameEvent, List<ReplacementApplication>, GameEvent?> applyStored)
    {
        if (done.Event is not ObjectMovedZoneEvent mv || entry == null || !cards.TryGet(entry.DefinitionId, out var def) || !IsAura(def)) return done;
        if (mv.NewObject.Zone != Zone.Battlefield)
            return Off(Ablation.HostKeptOnRedirect) ? done : done with { Event = mv with { NewObject = WithHost(mv.NewObject, null) } };
        bool Legal(GameObject h) => LegalHost(mv.OldObjectId, def!, def!.Colors, entry.EntersUnder, h, state, cards);
        if (IsSpell(mv, state, cards))
        {
            if (EffectHooks.HostOf(mv.NewObject, state) is { } target && Legal(target)) return done;
        }
        else
        {
            var options = state.Battlefield.Where(id => state.Objects.TryGetValue(id, out var h) && Legal(h)).Select(id => id.ToString(CultureInfo.InvariantCulture)).ToImmutableArray();
            if (!options.IsEmpty)
            {
                while (ep.TryAnswer(out var answer))
                    if (options.Contains(answer))
                        return done with { Event = mv with { NewObject = WithHost(mv.NewObject, int.Parse(answer, CultureInfo.InvariantCulture)) } };
                return new ReplacementOutcome(null, done.Applied, null, EntryAsk: new EntryAsk(entry.EntersUnder, mv.OldObjectId, entry.DefinitionId, "enchant", options, false,
                    $"Choose what {def!.Name} enchants as it enters (303.4f)."));
            }
        }
        if (mv.FromZone != Zone.Stack) return new ReplacementOutcome(null, new List<ReplacementApplication>(), null) { Stays = true };
        var applied = done.Applied.Where(a => a.Kind is "moveZone" or ReplacementEngine.CommanderReturnKind).ToList();
        var instead = applyStored(mv with { NewObject = WithHost(mv.NewObject, null) with { Zone = Zone.Graveyard, Tapped = false, PlusOneCounters = 0, ChosenType = null, ChosenColor = null, ChosenWord = null } }, applied);
        return done with { Event = instead, Applied = applied };
    }

    /// <summary>303.4f: the move is an Aura spell resolving (a spell that only became a copy of an Aura as it entered had no target).</summary>
    private static bool IsSpell(ObjectMovedZoneEvent mv, GameState state, CardDatabase cards)
        => mv.FromZone == Zone.Stack && state.Objects.TryGetValue(mv.OldObjectId, out var old) && cards.TryGet(old.DefinitionId, out var printed) && IsAura(printed);
}

public sealed partial class GameEngine
{
    // map: keyword enchant
    /// <summary>303.4a, 702.5a: what an Aura spell may target. Its controller is "you"; hexproof, shroud and protection stop it (702.11b,
    /// 702.18a, 702.16b).</summary>
    private ImmutableArray<TargetOption> AuraTargetOptions(CardDefinition def, int caster)
        => State.Battlefield.Where(id => WhyNotEnchant(def, id, caster) == null)
            .Select(id => new TargetOption(TargetType.Permanent, id, $"{Cards.Get(State.Objects[id].DefinitionId).Name} #{id}", WardFor(State.Objects[id], caster))).ToImmutableArray();

    private string? WhyNotEnchant(CardDefinition def, int hostId, int caster)
    {
        if (!State.Objects.TryGetValue(hostId, out var h) || h.Zone != Zone.Battlefield) return $"Target permanent {hostId} is no longer on the battlefield.";
        string name = Cards.TryGet(h.DefinitionId, out var hd) && hd != null ? hd.Name : h.DefinitionId;
        if (WhyUntargetable(h, caster, def.Colors) is string why) return $"Target {name} #{hostId} {why}";
        return Auras.LegalHost(-1, def, def.Colors, caster, h, State, Cards) ? null : $"{def.Name} can't enchant {name} #{hostId} (303.4a).";
    }

    /// <summary>608.3b-c: the host an Aura spell brings along as it resolves: its target, read from the stack at the move and again at the
    /// resume of a paused one (I18). Null for any other move.</summary>
    private int? HostOfResolvingAura(GameObject old, Zone to)
        => old.Zone == Zone.Stack && to == Zone.Battlefield && Cards.TryGet(old.DefinitionId, out var d) && Auras.IsAura(d)
            ? State.Stack.FirstOrDefault(s => s.Kind == StackItemKind.Spell && s.SourceObjectId == old.Id)?.Targets.FirstOrDefault(t => t.Type == TargetType.Permanent)?.Id : null;

    private bool IsAuraSpell(StackItem st) => st.Kind == StackItemKind.Spell && Cards.TryGet(st.DefinitionId, out var d) && Auras.IsAura(d);

    /// <summary>704.5m: every Aura that enchants nothing, or something it can't enchant (303.4c-d), in battlefield order.</summary>
    private IEnumerable<(int Id, string Why)> StrandedAuras(GameState s0)
    {
        if (Auras.Off(Auras.Ablation.NoSba)) yield break;
        foreach (var id in s0.Battlefield)
        {
            if (!s0.Objects.TryGetValue(id, out var o) || !EffectHooks.TryEffectiveDef(o, s0, Cards, out var def) || !Auras.IsAura(def)) continue;
            if (EffectHooks.HostOf(o, s0) is not { } h) yield return (id, "704.5m: an Aura that enchants nothing");
            else if (IsCreature(o) || !Auras.LegalHost(id, def!, EffectHooks.EffectiveColors(o, s0, Cards), EffectHooks.DerivedController(o, s0, Cards), h, s0, Cards))
                yield return (id, "704.5m: an Aura that can't enchant what it is attached to");
        }
    }

    /// <summary>101.4, 613.7m: permanents returned in one event are handled in turn order of the players they enter under, so each player's
    /// choices (what an Aura enchants) come in that order.</summary>
    private ImmutableArray<MoveIntent> InTurnOrder(ImmutableArray<MoveIntent> moves)
        => Auras.Off(Auras.Ablation.SeatOrder) ? moves
            : moves.OrderBy(m => (m.ControllerOverride is int p ? p - State.ActivePlayer + State.Players.Length : 0) % State.Players.Length).ToImmutableArray();
}
