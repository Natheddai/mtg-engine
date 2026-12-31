// A payment whose mana sources, once used, made less than they were chosen for (601.2h, 602.2b, 508.1j, 118.12, 734.1; DECISIONS D98).
// A source that counts ("{T}: add {G} for each creature you control") makes what the count is when it is used, and another chosen source can
// have sacrificed one of those creatures first. The answer was checked with the full amount, so the payment can come up short.
using System;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>What pays once the chosen mana sources are used. MadeLess: one of them made less mana than it was chosen for. Gone: how many players had
/// left the game when the payment began. Either makes a payment that no longer works the player's to take back; anything else is an engine bug (I15).</summary>
internal abstract record PayTail(int Payer) : ReplacementTail
{
    public bool MadeLess { get; init; }
    public int Gone { get; init; }
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablation (PaymentReversalTests): a short payment is the engine bug it was taken for before 0.3.64.</summary>
    internal bool TestShortPaymentThrows { get; set; }

    /// <summary>601.2g-h, 602.2b, 508.1i-j, 118.12: use the chosen sources, then pay.</summary>
    private bool PayWithSources(int pi, ImmutableArray<ManaSourceOption> sources, PayTail then)
    {
        if (then is CastPayTail or ActivationPayTail) _paying = true; // 401.5
        return CommitSources(pi, sources, then with { Gone = State.Players.Count(p => p.HasLeft) });
    }

    /// <summary>Whether this payment may come up short: a chosen source made less than it was chosen for, or someone left while it was being made.</summary>
    private bool MayFallShort(PayTail t) => !TestShortPaymentThrows && (t.MadeLess || State.Players.Count(p => p.HasLeft) > t.Gone);

    private static ReplacementTail Noting(ReplacementTail then, ManaSourceOption s, ImmutableArray<(ManaColor Color, int Amount, ManaPile? Tag)> made)
        => then is PayTail { MadeLess: false } p && Enum.GetValues<ManaColor>().Any(c => Numbers.Sum(made.Where(m => m.Color == c), m => m.Amount) < s.Produced.ForColor(c)) ? p with { MadeLess = true } : then;

    /// <summary>Whether the activation can still be paid once its sources are used: its mana, its own permanent and those chosen to be sacrificed.</summary>
    private bool ActivationStillPayable(ActivationPayTail t)
    {
        if (!State.Players[t.Payer].IsAlive) return false;
        if (!t.Cost.IsZero && State.Players[t.Payer].Mana.Pay(t.Cost, t.GenericFrom, t.HybridAs.IsDefaultOrEmpty ? null : t.HybridAs, null, SpendRank(t.Payer, null, t.SourceId)) == null) return false;
        var c = t.Costs;
        bool usesSource = c.Tap || c.Untap || c.Exert || c.SacrificeSelf || c.ExileSelf || c.DiscardSelf || c.RemoveP1P1 > 0 || c.RemoveNamed != null || c.RemoveXKind != null || c.Loyalty != null;
        return (!usesSource || State.Objects.ContainsKey(t.SourceId)) && t.SacrificeIds.All(id => State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield && Ctl(o, StoredCtl.Actions) == t.Payer);
    }

    /// <summary>734.1: the activation is taken back: it leaves the stack, it doesn't count as this turn's activation, and what it alone triggered (a
    /// permanent that became its target) didn't trigger. The mana made stays, as for a cast. Its player has priority again.</summary>
    private bool ReverseActivation(ActivationPayTail t)
    {
        if (State.Players[t.Payer].IsAlive) Append(new ActivationReversedEvent(0, t.Announced, t.StackId < 0 ? null : t.StackId, t.Payer, t.SourceId, t.AbilityIndex, t.OncePerTurn, t.Equip, TriggeredBy(t.Announced, t.Announced)) { Loyalty = t.Costs.Loyalty != null });
        Append(new PriorityResetEvent(0, AliveOrNext(t.Payer)));
        return true;
    }

    /// <summary>What an attack changes on each attacker, read before it is declared, so that it can be taken back.</summary>
    private ImmutableArray<AttackedBefore> AttackersBefore(ImmutableArray<AttackAssignment> assignments)
    {
        var taps = TappedByDeclaration(assignments);
        return assignments.Where(a => State.Objects.ContainsKey(a.AttackerId)).Select(a => new AttackedBefore(a.AttackerId, State.Objects[a.AttackerId].AttackedTurn, taps.Contains(a.AttackerId))).ToImmutableArray();
    }

    /// <summary>734.1, 508.1: the declaration is taken back: the attackers it tapped are untapped, nothing it did triggered, and the active player declares
    /// again. If that player is the one who left, nobody attacks (800.4j).</summary>
    private bool ReverseAttack(AttackPayTail t)
    {
        if (State.Players[t.Payer].IsAlive) Append(new AttackReversedEvent(0, t.DeclSeq, t.Payer, t.Before, TriggeredBy(t.DeclSeq, t.DeclaredUpTo)));
        return true;
    }

    /// <summary>The waiting triggers that the events <paramref name="from"/> to <paramref name="to"/> caused.</summary>
    private ImmutableArray<int> TriggeredBy(int from, int to)
        => State.QueuedTriggers.Where(q => q.TriggeringEventSeq >= from && q.TriggeringEventSeq <= to).Select(q => q.TriggerId).ToImmutableArray();
}
