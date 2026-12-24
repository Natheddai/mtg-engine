using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>0.3.42 (v0.28, §3, D78; 509.1c): block requirements ("target creature blocks it this turn if able", Grappling Hook).
/// A requirement binds a defender's declaration when its attacker attacks that defender and its blocker could block it (CanBlock:
/// untapped, able to block, evasion). The declaration must obey the most requirements that can be obeyed without breaking a
/// restriction (509.1c), counting the attacker's minimum number of blockers (menace, 509.1b) met with the defender's other creatures.
/// That maximum is found by exhaustive search over at most <see cref="BlockRequirementExactLimit"/> binding requirements, and by a
/// bounded greedy search above that (a declared approximation, ruling dc162a4 review Q3: the decision record notes it).</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablation (0.3.42): block requirements are ignored at declaration. Never set by engine code.</summary>
    internal static bool TestNoBlockRequirement { get; set; }

    /// <summary>TEST-ONLY: the exact search's bound (8 in the engine); a test lowers it to reach the greedy path.</summary>
    internal static int BlockRequirementExactLimit { get; set; } = 8;

    /// <summary>A note for the DecisionLoggedEvent of the answer being judged (Q3); cleared at every submit.</summary>
    private string? _decisionNote;

    /// <summary>509.1c: this defender's binding requirements, in the order they were created, each once.</summary>
    private List<BlockAssignment> BindingRequirements(int defender)
    {
        var res = new List<BlockAssignment>();
        var all = AllBlockRequirements(defender);
        if (all.Count == 0) return res;
        var attacking = DeclaredAttackersOn(defender).Select(a => a.AttackerId).ToHashSet();
        foreach (var r in all)
        {
            if (res.Contains(r) || !attacking.Contains(r.AttackerId)) continue;
            if (!State.Objects.TryGetValue(r.BlockerId, out var b) || !State.Objects.TryGetValue(r.AttackerId, out var a)) continue;
            if (CanBlock(b, a, defender) != null) continue; // a requirement that can't be obeyed (tapped, flying, can't block) binds nothing
            res.Add(r);
        }
        return res;
    }

    /// <summary>The stated pairs, then "all creatures your opponents control able to block that creature this turn do so" as pairs: every creature on the
    /// battlefield now, for an attacker that is still that object (400.7) and a defender who is an opponent of the spell's controller (611.2c).</summary>
    private List<BlockAssignment> AllBlockRequirements(int defender)
    {
        var res = (State.BlockRequirements ?? ImmutableList<BlockAssignment>.Empty).ToList();
        foreach (var b in State.BlockAllRequirements ?? ImmutableList<BlockAllRequirement>.Empty)
            if (b.Player != defender && State.Objects.ContainsKey(b.AttackerId))
                foreach (var id in State.Battlefield)
                    if (IsCreature(State.Objects[id]) && Ctl(State.Objects[id], StoredCtl.Actions) == defender
                        && ((TestModesAblation & ModesAblation.BlockersLocked) == 0 || State.Objects[id].EnteredTurnNumber < State.TurnNumber)) res.Add(new BlockAssignment(id, b.AttackerId));
        return res;
    }

    /// <summary>509.1c: the most of <paramref name="reqs"/> one legal declaration can obey, one such declaration (the obeyed pairs plus
    /// any further blockers an attacker's minimum needs), and whether the bounded greedy search found it.</summary>
    private (int Max, ImmutableArray<BlockAssignment> Declaration, bool Greedy) RequirementMaximum(int defender, List<BlockAssignment> reqs)
    {
        if (reqs.Count == 0) return (0, ImmutableArray<BlockAssignment>.Empty, false);
        if (reqs.Count <= BlockRequirementExactLimit)
        {
            int n = reqs.Count;
            foreach (int mask in Enumerable.Range(1, (1 << n) - 1).OrderByDescending(m => System.Numerics.BitOperations.PopCount((uint)m)).ThenBy(m => m))
            {
                var chosen = Enumerable.Range(0, n).Where(i => (mask & (1 << i)) != 0).Select(i => reqs[i]).ToList();
                if (Realize(defender, chosen) is { } decl) return (chosen.Count, decl, false);
            }
            return (0, ImmutableArray<BlockAssignment>.Empty, false);
        }
        var kept = new List<BlockAssignment>();
        var best = ImmutableArray<BlockAssignment>.Empty;
        foreach (var r in reqs)
        {
            kept.Add(r);
            if (Realize(defender, kept) is { } decl) best = decl;
            else kept.RemoveAt(kept.Count - 1);
        }
        // The greedy answer is the true maximum with one such attacker, or when no attacker needs two blockers: every blocker then obeys one requirement
        // of its own. It is an approximation only when attackers compete for blockers and one of them has a minimum above 1.
        var attackers = reqs.Select(r => r.AttackerId).Distinct().ToList();
        return (kept.Count, best, attackers.Count > 1 && attackers.Any(a => State.Objects.TryGetValue(a, out var ao) && MinimumBlockers(ao) > 1));
    }

    /// <summary>A legal declaration obeying exactly the requirements in <paramref name="chosen"/> (each blocker blocks one attacker),
    /// with the fewest further blockers that each attacker's minimum needs (509.1b), or null when there is none.</summary>
    private ImmutableArray<BlockAssignment>? Realize(int defender, List<BlockAssignment> chosen)
    {
        if (chosen.Select(r => r.BlockerId).Distinct().Count() != chosen.Count) return null;
        var used = chosen.Select(r => r.BlockerId).ToHashSet();
        var needs = new List<(GameObject Attacker, int More)>();
        foreach (var g in chosen.GroupBy(r => r.AttackerId))
        {
            if (!State.Objects.TryGetValue(g.Key, out var ao)) return null;
            int more = MinimumBlockers(ao) - g.Count();
            if (more > 0) needs.Add((ao, more));
        }
        var extra = new List<BlockAssignment>();
        bool Fill(int i)
        {
            if (i == needs.Count) return true;
            var (a, more) = needs[i];
            var cands = State.Battlefield.Where(id => !used.Contains(id) && State.Objects.TryGetValue(id, out var o) && CanBlock(o, a, defender) == null).ToList();
            return Pick(cands, 0, more, a.Id, i);
        }
        bool Pick(List<int> cands, int from, int left, int attackerId, int i)
        {
            if (left == 0) return Fill(i + 1);
            for (int k = from; k <= cands.Count - left; k++)
            {
                used.Add(cands[k]); extra.Add(new BlockAssignment(cands[k], attackerId));
                if (Pick(cands, k + 1, left - 1, attackerId, i)) return true;
                used.Remove(cands[k]); extra.RemoveAt(extra.Count - 1);
            }
            return false;
        }
        if (!Fill(0)) return null;
        return chosen.Concat(extra).ToImmutableArray();
    }

    /// <summary>509.1c at the declaration: null when it obeys as many requirements as can be obeyed, else why not (I15).</summary>
    private string? CheckBlockRequirements(int defender, ImmutableArray<BlockAssignment> declared)
    {
        if (TestNoBlockRequirement) return null;
        var reqs = BindingRequirements(defender);
        if (reqs.Count == 0) return null;
        var (max, best, greedy) = RequirementMaximum(defender, reqs);
        if (greedy)
            _decisionNote = $"509.1c: the most block requirements that can be obeyed ({max} of {reqs.Count}) was found by the bounded greedy search (more than {BlockRequirementExactLimit}; a declared approximation).";
        int obeyed = reqs.Count(declared.Contains);
        if (obeyed >= max) return null;
        var miss = best.FirstOrDefault(r => reqs.Contains(r) && !declared.Contains(r)) ?? reqs.First(r => !declared.Contains(r));
        _decisionNote = null;
        return $"{BlockLabel(miss.BlockerId)} must block {BlockLabel(miss.AttackerId)} if able: this declaration obeys {obeyed} of the block requirements and {max} can be obeyed (509.1c).";
    }

    private string BlockLabel(int id)
    {
        string nm = id.ToString();
        if (State.Objects.TryGetValue(id, out var o)) { try { nm = $"{Cards.Get(o.DefinitionId).Name} #{id}"; } catch { nm = $"{o.DefinitionId} #{id}"; } }
        return nm;
    }

    /// <summary>The request's requirement fields (PlayerApi 1.6.0): null/0 when no requirement binds this defender.</summary>
    private DeclareBlockersRequest WithRequirements(DeclareBlockersRequest req)
    {
        var reqs = BindingRequirements(req.PlayerIndex);
        if (reqs.Count == 0) return req;
        var (max, best, _) = RequirementMaximum(req.PlayerIndex, reqs);
        return req with { Requirements = reqs.ToImmutableArray(), MustObey = max, Suggested = best };
    }
}
