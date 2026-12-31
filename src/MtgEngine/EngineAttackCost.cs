using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>0.3.42 (D77; 508.1d-j): an attack's payment after its staged sources: the mana from the live pool with the stored
/// answer, the Phyrexian life as life loss (119.4, routed, I6), then the attack triggers (508.2a).</summary>
internal sealed record AttackPayTail(int Player, ImmutableArray<AttackAssignment> Assignments, int DeclSeq, ManaCost Cost,
    Dictionary<ManaColor, int>? GenericFrom, ImmutableArray<string> HybridAs, bool ManaPaid = false) : PayTail(Player)
{
    /// <summary>D98 (734.1): the attackers as they were before the declaration, and the last event of declaring and tapping them.</summary>
    public ImmutableArray<AttackedBefore> Before { get; init; } = ImmutableArray<AttackedBefore>.Empty;
    public int DeclaredUpTo { get; init; }
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablation (0.3.42): attackCost ignored (the attack is free). Never set by engine code.</summary>
    internal static bool TestNoAttackCost { get; set; }
    /// <summary>TEST-ONLY ablation (0.3.56): the cost is read again when it is paid, not locked in (508.1h).</summary>
    internal static bool TestAttackCostReread { get; set; }

    /// <summary>508.1d, 508.1h: what one creature attacking <paramref name="defender"/> costs: every attackCost of a permanent that
    /// player controls (several add up, Norn's Annex ruling 2011-06-01). D107: attacking a planeswalker of theirs costs only what covers "you or planeswalkers you control".</summary>
    internal ManaCost AttackCostOf(int defender, bool planeswalker = false)
    {
        var total = ManaCost.Zero;
        if (TestNoAttackCost) return total;
        foreach (var id in State.Battlefield)
        {
            if (!State.Objects.TryGetValue(id, out var o) || Ctl(o) != defender) continue;
            foreach (var rs in EffectHooks.EffectiveRuleStatics(o, State, Cards))
                if (rs.Node == "attackCost" && rs.Cost != null && (!planeswalker || rs.Player == Planeswalkers.Covers || Planeswalkers.Off(Planeswalkers.Ablation.YouCoversThem)))
                    for (int n = rs.Per == null ? 1 : CountMatching(rs.Per, id, defender); n > 0; n--) total = Costs.Add(total, rs.Cost); // E10 (508.1h): "{X}, where X is the number of ..."
        }
        return PlusAttackTaxes(total, defender, planeswalker); // D118
    }

    /// <summary>508.1h: the declaration's total, locked in when it is asked for.</summary>
    private ManaCost AttackCostTotal(ImmutableArray<AttackAssignment> assignments)
    {
        var total = ManaCost.Zero;
        var perDefender = new Dictionary<(int, bool), ManaCost>();
        foreach (var a in assignments)
        {
            var what = (a.DefenderPlayerIndex, a.PlaneswalkerId != null);
            if (!perDefender.TryGetValue(what, out var c)) perDefender[what] = c = AttackCostOf(what.DefenderPlayerIndex, what.Item2);
            if (!c.IsZero) total = Costs.Add(total, c);
        }
        return total;
    }

    /// <summary>Q4 (review 3e69875): the creatures the declaration taps (508.1f), which can't also tap for mana to pay (508.1g comes
    /// after 508.1f); a vigilant attacker isn't tapped, so its mana ability stays usable.</summary>
    private HashSet<int> TappedByDeclaration(ImmutableArray<AttackAssignment> assignments)
        => assignments.Where(a => State.Objects.TryGetValue(a.AttackerId, out var o) && !o.Tapped && !HasKeyword(o, Keywords.Vigilance))
            .Select(a => a.AttackerId).ToHashSet();

    private List<PlanSource> AttackPaymentSources(int pi, ImmutableArray<AttackAssignment> assignments)
    {
        var tapped = TappedByDeclaration(assignments);
        return PaymentSources(pi, null, null, null).Where(s => !tapped.Contains(s.ObjectId)).ToList();
    }

    /// <summary>508.1h-i: pose the payment, or refuse the declaration (I15) when nothing the player has can pay it.</summary>
    private SubmitResult RequestAttackCost(int pi, ImmutableArray<AttackAssignment> assignments, ManaCost cost)
    {
        var pool = State.Players[pi].Mana;
        int life = State.Players[pi].Life;
        var sources = AttackPaymentSources(pi, assignments);
        var plan = pool.CanPay(cost, p => !p.Restricted) ? ImmutableArray<ManaStep>.Empty : PlannedPreferringMana(pool, cost, sources, life)?.Mana;
        if (plan == null)
        {
            int most = Numbers.Add(pool.Flatten(p => !p.Restricted).Total, Numbers.Sum(sources, s => s.Variants.Max(v => v.Produced.Total)));
            return SubmitResult.Fail($"Attacking with these creatures costs {cost}; you can pay at most {most} mana{(cost.HasPhyrexian ? $" and {life} life" : "")} (508.1h).");
        }
        var opts = SourceOptions(sources);
        var sug = ImmutableArray.CreateBuilder<int>(plan.Value.Length);
        foreach (var st in plan.Value)
            for (int i = 0; i < opts.Length; i++)
                if (opts[i].ObjectId == st.ObjectId && opts[i].Type == st.Type && opts[i].AbilityIndex == st.AbilityIndex && opts[i].Choice == st.Choice)
                { sug.Add(i); break; }
        Pending = new AttackCostRequest(NextReq(), pi, assignments, cost, pool, life, opts, sug.ToImmutable()) { Cancelable = true };
        return SubmitResult.Success();
    }

    /// <summary>508.1i-j: the payment answer. Checked whole against live state first (the options, the projected pool, the life);
    /// then committed in rule order: the declaration and taps (508.1a-f), the mana abilities (508.1i), the payment (508.1j), the
    /// attack triggers (508.2a).</summary>
    private SubmitResult SubmitAttackCost(AttackCostRequest req, AttackCostResponse resp)
    {
        if (req.PlayerIndex != State.ActivePlayer) return SubmitResult.Fail("Only the active player pays for an attack.");
        var sources = AttackPaymentSources(req.PlayerIndex, req.Assignments);
        var live = SourceOptions(sources);
        if (!live.SequenceEqual(req.Options)) return SubmitResult.Fail("The mana sources on offer changed; answer the current request.");
        var seen = new HashSet<int>();
        var pool = State.Players[req.PlayerIndex].Mana;
        var chosen = ImmutableArray.CreateBuilder<ManaSourceOption>();
        foreach (var i in resp.Sources.IsDefault ? ImmutableArray<int>.Empty : resp.Sources)
        {
            if (i < 0 || i >= req.Options.Length) return SubmitResult.Fail($"Mana source option {i} is not offered.");
            if (!seen.Add(req.Options[i].ObjectId)) return SubmitResult.Fail($"Object {req.Options[i].ObjectId} can be used for mana only once.");
            pool = WithSource(pool, req.PlayerIndex, req.Options[i]);
            chosen.Add(req.Options[i]);
        }
        int life = State.Players[req.PlayerIndex].Life;
        if (resp.HybridAs is { Length: > 0 } named && ManaCost.LifeFor(named) > life)
            return SubmitResult.Fail($"Paying {req.Cost} that way costs {ManaCost.LifeFor(named)} life; you have {life} (119.4).");
        var paid = pool.Pay(req.Cost, resp.GenericFrom, resp.HybridAs, null, p => p.Restricted ? -1 : 2, life);
        if (paid == null)
            return SubmitResult.Fail($"With these sources the pool would be {FormatPool(pool)}, which can't pay {req.Cost} (508.1h: no partial payment).");
        Pending = null;
        var before = AttackersBefore(req.Assignments);
        var dev = DeclareAndTap(req.PlayerIndex, req.Assignments);
        PayWithSources(req.PlayerIndex, chosen.ToImmutable(),
            new AttackPayTail(req.PlayerIndex, req.Assignments, dev.Seq, req.Cost, resp.GenericFrom, paid.HybridAs.IsDefault ? ImmutableArray<string>.Empty : paid.HybridAs) { Before = before, DeclaredUpTo = _seq - 1 });
        if (Paused()) return SubmitResult.Success(); // resume pays and runs the triggers
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>508.1j after the staged sources: the mana from the live pool (it equals the projected pool the answer was checked
    /// against; a mismatch is an engine bug, I15 fail-hard), then the Phyrexian life, then 508.2a.</summary>
    private bool RunAttackPay(AttackPayTail t)
    {
        if (TestAttackCostReread && !t.ManaPaid) t = t with { Cost = AttackCostTotal(t.Assignments) };
        if (!t.ManaPaid)
        {
            var pool = State.Players[t.Player].Mana;
            var paid = pool.Pay(t.Cost, t.GenericFrom, t.HybridAs.IsEmpty ? null : t.HybridAs, null, p => p.Restricted ? -1 : 2, int.MaxValue);
            if ((paid == null || !State.Players[t.Player].IsAlive) && MayFallShort(t)) return ReverseAttack(t); // D98 (734.1)
            if (paid == null) throw new InvalidOperationException($"attack cost {t.Cost} unpayable at commit (pool {FormatPool(pool)}; checked at choice time)");
            Append(new ManaPoolSetEvent(0, t.Player, paid.After, paid.HybridAs.IsDefaultOrEmpty ? default : paid.HybridAs, paid.Spent.IsDefaultOrEmpty ? default : paid.Spent));
            int lifeDue = ManaCost.LifeFor(paid.HybridAs);
            if (lifeDue > 0) return LoseLifeNPausable(t.Player, lifeDue, t with { ManaPaid = true }); // 119.4: paying life is losing it
        }
        AttackTriggers(t.Player, t.Assignments, t.DeclSeq);
        return true;
    }

    /// <summary>The AttackCosts an AttackerOption carries (null when no foe has an attackCost).</summary>
    private ImmutableArray<ManaCost>? AttackCostsFor(ImmutableArray<int> foes)
    {
        var costs = foes.Select(p => AttackCostOf(p)).ToImmutableArray();
        return costs.All(c => c.IsZero) ? null : costs;
    }
}
