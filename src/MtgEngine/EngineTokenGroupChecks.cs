using System;
using System.Collections.Generic;
using System.Linq;

namespace MtgEngine;

/// <summary>TEST-ONLY (D122): what TokenGroupTests compares. Nothing here is read by the engine.</summary>
public sealed partial class GameEngine
{
    /// <summary>Every answer that a loop over groups takes from one member for all of them, for this permanent, without its own id.</summary>
    internal string TestAnswersOf(int id, IReadOnlyList<int> blockers)
    {
        var o = State.Objects[id]; var s = State; var sb = new System.Text.StringBuilder();
        void Say(string what, object? v) => sb.Append(what).Append('=').Append(v).Append('\n');
        void All(string what, IEnumerable<object?> v) => Say(what, string.Join(",", v));
        int ctl = Ctl(o); Say("controller", ctl);
        var (types, subtypes) = EffectHooks.DerivedTypes(o, s, Cards); All("types", types); All("subtypes", subtypes);
        All("colours", EffectHooks.EffectiveColors(o, s, Cards)); Say("size", EffectHooks.LayeredPT(o, s, Cards));
        All("keywords", EffectHooks.EffectiveKeywords(o, s, Cards).OrderBy(k => k, StringComparer.Ordinal)); All("rules", GroupRules.On(o, s, Cards)); All("ward", EffectHooks.WardCosts(o, s, Cards)); Say("ward in all", EffectHooks.WardPayment(o, s, Cards));
        All("triggers", EffectHooks.EffectiveTriggers(o, s, Cards).Select(t => (object)System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(t)));
        All("granted", EffectHooks.GrantedAbilitiesOf(o, s, Cards).Select(g => (object)$"{g.SourceDefId}#{g.Index}")); Say("no abilities", EffectHooks.AbilitiesRemoved(o, s, Cards));
        Say("cost changes", Costs.TestChangesOf(o, s, Cards)); All("rule statics", EffectHooks.EffectiveRuleStatics(o, s, Cards).Select(r => r.Node)); All("mana", ManaAbilitiesOf(o));
        All("mana facts", ManaSourceOf(new TokenGroup(o, null), true, true)?.Ways.Select(w => (object)$"{w.Mask} {w.Amount} {w.Usable} {w.Cost} {w.Life} {w.Times} {w.Unsure} {w.Restricted}") ?? Array.Empty<object>()); // 0.3.89 (D124)
        Say("legendary", EffectHooks.TryEffectiveDef(o, s, Cards, out var def) ? $"{def!.Name} {def.IsLegendary}" : "?"); Say("storied", PrintsStoried(o)); Say("sick", IsSummoningSick(o));
        Say("loyalty", IsPlaneswalker(o) ? Planeswalkers.LoyaltyOf(o) : null); Say("goaded", o.GoadedBy); Say("deals first", DealsThisStep(o, true)); Say("deals", DealsThisStep(o, false));
        bool may = CanAttackAtAll(o, s.ActivePlayer); Say("may attack", may); Say("fewest blockers", MinimumBlockers(o));
        if (may) { var foes = FoesOf(s.ActivePlayer); var must = MustAttack(o, foes, _ => true, AttackablePlaneswalkers(s.ActivePlayer)); Say("must attack", must == null ? null : string.Join(",", must.Players)); Say("barred", BarredFrom(o)); }
        if (s.Combat is { } c)
        {
            if (TokenGroups.AttackerIn(c, id) is { } a && c.InCombat(a)) All("may be blocked by", blockers.Select(b => (object)(b != id && s.Objects.TryGetValue(b, out var bo) && CanBlock(bo, o, a.DefenderPlayerIndex) == null)));
            All("may block", c.Attackers.Where(x => s.Objects.TryGetValue(x.AttackerId, out var ao) && Ctl(ao) != ctl).Take(40).Select(x => (object)(CanBlock(o, s.Objects[x.AttackerId], ctl) == null))); // an attacker of its own side is no question (509.1a)
        }
        All("abilities", AbilitiesOffered(ctl, new[] { id }).Select(x => (object)$"{x.Action with { CardObjectId = 0 }} {x.NeedsMana}"));
        Say("candidate", Amounts.FullCandidate(o, s, Cards).View with { Types = null!, Subtypes = null, Supertypes = null, Colors = null, Attached = null });
        return sb.ToString();
    }
    /// <summary>The lists beside the state against the whole board: each must hold every permanent it is about.</summary>
    internal string? TestListsMiss()
    {
        var s = State;
        foreach (TriggerEvent e in Enum.GetValues<TriggerEvent>())
            if (e != TriggerEvent.None && s.Battlefield.Where(id => EffectHooks.EffectiveTriggers(s.Objects[id], s, Cards).Any(t => t.On(e))).Except(TokenGroups.MayWatch(s, Cards, e)).Any()) return $"a permanent that watches for {e}";
        foreach (int id in s.Battlefield)
        {
            var o = s.Objects[id];
            var on = s.Battlefield.Where(a => EffectHooks.HostOf(s.Objects[a], s)?.Id == id).ToList();
            if (!on.SequenceEqual(TokenGroups.MayBeOn(id, s).Where(a => EffectHooks.HostOf(s.Objects[a], s)?.Id == id))) return $"what is attached to {id}";
            if (o.HoneCounters > 0 && !TokenGroups.MayBeHoned(s).Contains(id)) return $"the hone counters of {id}";
            if (Costs.TestChangesOf(o, s, Cards) > 0 && !TokenGroups.MayChangeCosts(s, Cards).Contains(id)) return $"the cost change of {id}";
            if (EffectHooks.EffectiveRuleStatics(o, s, Cards).Count > 0 && !TokenGroups.MayHave(s, Cards, d => d.RuleStatics != null).Contains(id)) return $"the rule static of {id}";
            if (s.Combat is not { } c) continue;
            if (!Equals(TokenGroups.AttackerIn(c, id), c.Attackers.FirstOrDefault(a => a.AttackerId == id))) return $"the attack of {id}";
            if (TokenGroups.IsBlocker(c, id) != c.Blockers.Any(b => b.BlockerId == id) || !TokenGroups.BlockersOf(c, id).SequenceEqual(c.Blockers.Where(b => b.AttackerId == id).Select(b => b.BlockerId))
                || !TokenGroups.BlockedBy(c, id).SequenceEqual(c.Blockers.Where(b => b.BlockerId == id).Select(b => b.AttackerId))) return $"the blocks of {id}";
        }
        return null;
    }
}
