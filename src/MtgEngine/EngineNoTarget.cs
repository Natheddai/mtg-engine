using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>PlayerApi 1.37.0 (D121; 601.2c, 602.2b): a spell (in the seat's hand or command zone) or an activated ability (of a permanent it controls, or of a card in its hand) that can't be
/// used because nothing is a legal target for it. AbilityIndex is the one an ActivateAbility entry would have, null for a spell; DefinitionId is the Adventure's for an Adventure. Reason:
/// what would be a target but for shroud, hexproof or protection, else what is missing. Sentence: the ability's text, null for a spell. It says nothing about timing or cost.</summary>
public sealed record NoTargetView(int ObjectId, string DefinitionId, int? AbilityIndex, string Reason, string? Sentence);

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablation (NoTargetTests): the reason never names what shroud, hexproof or protection stopped.</summary>
    internal static bool TestNoTargetUnexplained { get; set; }

    /// <summary>Set only while <see cref="WhyNoTarget"/> asks what would be a target if shroud, hexproof and protection weren't there. No offer and no legality check ever runs with it set.</summary>
    private bool _asIfUnprotected;

    private sealed record NoTargetsKept(GameState State, DecisionRequest Request, ImmutableArray<NoTargetView>? List);
    private NoTargetsKept? _noTargets;

    /// <summary>The list for a seat that is being asked for an action, null for any other view and when it is empty. The offer is taken as it is: what is on it has its targets.</summary>
    internal ImmutableArray<NoTargetView>? NoTargetsFor(int seat)
    {
        if (IsSandbox || PendingFor(seat) is not PriorityActionRequest req || req.PlayerIndex != seat) return null;
        if (_noTargets is { } kept && ReferenceEquals(kept.State, State) && ReferenceEquals(kept.Request, req)) return kept.List;
        var offered = req.Available.Where(a => a.Type is PriorityActionType.CastSpell or PriorityActionType.CastAdventure or PriorityActionType.ActivateAbility)
            .Select(a => (a.CardObjectId, a.DefinitionId, a.Type == PriorityActionType.ActivateAbility ? a.AbilityIndex : -1)).ToHashSet();
        var res = ImmutableArray.CreateBuilder<NoTargetView>();
        var commanders = State.Command.Where(id => State.Objects.TryGetValue(id, out var co) && co.CommanderKey != null && co.OwnerIndex == seat);
        foreach (int id in State.Players[seat].Hand.Concat(commanders))
        {
            if (!State.Objects.TryGetValue(id, out var o) || !Cards.TryGet(o.DefinitionId, out var def) || def == null) continue;
            Spell(id, def);
            if (o.Zone == Zone.Hand && def.AdventureId is { } aid && Cards.TryGet(aid, out var adv) && adv != null) Spell(id, adv);
        }
        if (TokenGroups.Of(State) == null) Abilities(State.Battlefield.Concat(State.Players[seat].Hand));
        else
        {
            // D122: the tokens of a group lack the same targets, and nothing here says which token.
            int start = res.Count;
            foreach (var g in TokenGroups.Each(State))
            {
                int from = res.Count; Abilities(new[] { g.Rep.Id }); int to = res.Count;
                if (to > from && g.Count > 1) foreach (int id in g) if (id != g.Rep.Id) for (int i = from; i < to; i++) res.Add(res[i] with { ObjectId = id });
            }
            var inOrder = res.Skip(start).OrderBy(v => v.ObjectId).ToList();
            res.Count = start; res.AddRange(inOrder);
            Abilities(State.Players[seat].Hand);
        }
        ImmutableArray<NoTargetView>? list = res.Count == 0 ? null : res.ToImmutable();
        _noTargets = new NoTargetsKept(State, req, list);
        return list;

        void Abilities(IEnumerable<int> ids)
        {
          foreach (int id in ids)
          {
            if (!State.Objects.TryGetValue(id, out var o) || o.Zone == Zone.Battlefield && Ctl(o, StoredCtl.Actions) != seat) continue;
            if (!AbilityDefOf(o, out var def) || !def.Supported || def.Activated == null) continue;
            foreach (var ab in def.Activated)
                if (ab.Zone == (o.Zone == Zone.Hand ? "hand" : "battlefield") && (ab.NeedsTarget || ab.Modal != null) && !offered.Contains((id, def.Id, ab.Index)))
                {
                    var views = (ab.Modal is { } modal ? modal.Modes.Select(m => AbilityAsSpell(def, m.Ability!, id)) : new[] { AbilityAsSpell(def, ab, id) }).ToList();
                    bool none = ab.Modal != null ? !HasLegalMode(def, ab, id, seat) : LegalTargetOptions(views[0], seat).IsEmpty;
                    if (none) res.Add(new NoTargetView(id, def.Id, ab.Index, WhyNoTarget(views, seat), Describe.ActivatedSentence(def, ab, Cards)));
                }
          }
        }

        void Spell(int id, CardDefinition def)
        {
            if (def.IsLand || !def.Supported || offered.Contains((id, def.Id, -1)) || HasLegalTargets(def, seat) || def.Overloaded != null) return; // 702.96a: overloaded, it needs none
            res.Add(new NoTargetView(id, def.Id, null, WhyNoTarget((def.Modal is { } m ? m.Modes.Where(x => x.NeedsTargets).Select(x => x.Spell!) : new[] { def }).ToList(), seat), null));
        }
    }

    /// <summary>Why none of these (a spell or an ability, or the modes of one) has a legal target: each thing that only shroud (702.18a), hexproof (702.11b-c) or protection (702.16b) keeps
    /// from being one, else what there is none of.</summary>
    private string WhyNoTarget(IReadOnlyList<CardDefinition> views, int seat)
    {
        var stopped = new List<string>();
        var missing = new List<string>();
        foreach (var view in views)
        {
            var would = ImmutableArray<TargetOption>.Empty;
            _asIfUnprotected = !TestNoTargetUnexplained;
            try { would = LegalTargetOptions(view, seat); } finally { _asIfUnprotected = false; }
            var may = would.IsEmpty ? would : LegalTargetOptions(view, seat); // a mode that has a target, of a spell that needs two of them: nothing stops that one
            foreach (var t in would.Where(t => !may.Any(m => m.Type == t.Type && m.Id == t.Id)))
                if (t.Type == TargetType.Player) stopped.Add($"{State.Players[t.Id].Name} would be a target, but has hexproof.");
                else if (t.Type == TargetType.Permanent) stopped.Add($"{NameFor(seat, t.Id)} would be a target, but has {StopperOf(State.Objects[t.Id], seat, view.Colors)}.");
            if (would.IsEmpty) missing.Add(TargetNoun(view));
        }
        if (stopped.Count == 0)
        {
            string none = Describe.AnyOf(missing.Distinct().ToList());
            return $"There is no {none}{(none.EndsWith(" target", StringComparison.Ordinal) ? "" : " to target")}."; // "... on the stack that has a target."
        }
        var said = stopped.GroupBy(x => x).ToList(); // "Goblin would be a target, but has shroud." once for every such Goblin
        const int most = 3;
        return string.Join(" ", said.Take(most).Select(g => g.Key)) + (said.Count > most ? $" The same goes for {said.Skip(most).Sum(g => g.Count())} more." : "");
    }

    /// <summary>The quality that stops <see cref="WhyUntargetable"/>, in the order it asks.</summary>
    private string StopperOf(GameObject o, int seat, IReadOnlyList<string>? colors)
    {
        if (HasKeyword(o, Keywords.Shroud)) return "shroud";
        if (Ctl(o, StoredCtl.Protection) != seat && HasKeyword(o, Keywords.Hexproof)) return "hexproof";
        var from = EffectHooks.ProtectionsOf(o, State, Cards);
        return "protection from " + string.Join(" and from ", (colors ?? Array.Empty<string>()).Where(c => EffectHooks.ProtectedFrom(from, new[] { c })).Select(Describe.ColorName).DefaultIfEmpty("it"));
    }

    /// <summary>What this spell or ability targets, as a noun: "creature you control", "spell on the stack".</summary>
    private string TargetNoun(CardDefinition view)
        => StackCopies.IsWord(view.TargetType) ? view.TargetType switch { StackCopies.YourTriggered => "triggered ability you control on the stack", StackCopies.WithTargets => "spell or ability on the stack that has a target", _ => "spell or ability on the stack" }
            : Auras.IsAura(view) ? Describe.Noun(EffectHooks.ParseSelectorCached(view.EnchantSelector!), false)
            : GraveyardCardTargetOf(view) is { } card ? Describe.Noun(card with { Controller = null }, false) + (card.Controller switch { "you" => " in your graveyard", "opponent" => " in an opponent's graveyard", _ => " in a graveyard" }) // 115.2
            : Describe.TargetNoun(TargetWordOf(view) ?? "", view.TargetQuality);
}
