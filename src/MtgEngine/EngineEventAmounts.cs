using System;
using System.Collections.Immutable;
using System.Linq;
// E10 (0.3.59, D93): amounts and objects a trigger's event supplies ("that many", "the result"), and the effects that count them: counters
// on this or on "it", doubled counters (701.10e), a whole hand discarded (701.9a), mana for each permanent, a mana ability that rolls.

namespace MtgEngine;

public sealed partial class GameEngine
{
    [Flags] internal enum E10Ablation
    {
        None = 0, NoEventAmount = 1, DoubleIgnoresGone = 2, ExertIgnored = 4, ExertEveryPlayer = 8, UntapStoredController = 16, HandOneByOne = 32, StoryAtStart = 64, NoPlannedCount = 128,
    }
    /// <summary>TEST-ONLY ablations (report). Never set by engine code.</summary>
    internal E10Ablation TestE10Ablation { get; set; }

    /// <summary>Does this trigger's effect read the event's amount? Then the trigger carries it (stamped as it is queued, I7).</summary>
    private bool UsesEventAmount(TriggerDef tr)
    {
        static bool Reads(ComputedAmount? a) => a?.Kind == "eventAmount";
        static bool In(ImmutableArray<AbilityEffect> l) => l.Any(e => Reads(e.Amount) || Reads(e.PowerAmount) || Reads(e.ToughnessAmount) || Reads(e.If?.Left) || Reads(e.If?.Right)
            || e.Results is { } rows && rows.Any(r => In(r.Effects)));
        return (TestE10Ablation & E10Ablation.NoEventAmount) == 0 && tr.Pump is { } p && (p.AmountFromEvent || p.List is { } list && In(list));
    }

    // map: effect addCounters
    /// <summary>122.1, 122.6: put N counters of a kind on a permanent, if it is still there (400.7); zero puts none.</summary>
    private bool RunCountersOn(int? id, AbilityEffect e, ReplacementTail next)
    {
        if (e.Value > 0 && id is int oid && State.Objects.TryGetValue(oid, out var o) && o.Zone == Zone.Battlefield)
        {
            string kind = e.CounterKind ?? "p1p1";
            Append(NamedCounters.Changed(o, kind, NamedCounters.CountOf(o, kind) + e.Value));
        }
        return RunTail(next, null);
    }

    // map: effect addCounters
    /// <summary>701.10e: put as many +1/+1 counters on it as it has now; none on a creature that left or has none.</summary>
    private bool RunDoubleCounters(AbilityRun run, ReplacementTail next)
    {
        if (run.TriggerObject is int id && State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield && o.PlusOneCounters > 0)
            Append(new CounterChangedEvent(0, id, o.PlusOneCounters * 2));
        return RunTail(next, null);
    }

    // map: effect discard
    /// <summary>701.9a, 603.2c: the whole hand is discarded as one event (one trigger group); the rest of the list knows how many cards
    /// that was ("this way"), wherever a replacement effect sent them.</summary>
    private bool RunDiscardHand(AbilityRun run, ReplacementTail next)
    {
        if (!State.Players[run.Controller].IsAlive) return RunTail(next, null);
        var hand = State.Players[run.Controller].Hand;
        if (next is AbilityEffectsTail n) next = n with { Run = n.Run with { DiscardedThisWay = hand.Length } };
        if (hand.IsEmpty) return RunTail(next, null);
        if ((TestE10Ablation & E10Ablation.HandOneByOne) != 0) return DiscardThese(run.Controller, hand, run, next);
        OpenGroup(ExileGroupKind, State, hand.ToImmutableHashSet());
        return DiscardThese(run.Controller, hand, run, new CloseGroupTail(ExileGroupKind, next));
    }

    /// <summary>607.2d: a selector's {"chosen": ...} read from what this permanent chose as it entered.</summary>
    private Selector BoundToSource(Selector s, int sourceId)
        => State.Objects.TryGetValue(sourceId, out var o) ? Selectors.BindChosen(s, o.ChosenType, o.ChosenColor) : s;

    /// <summary>608.2h: a mana effect with its count ("for each", "equal to the number of") read now.</summary>
    private AbilityEffect WithCount(AbilityEffect e, int controller, int sourceId)
        => e.Amount is { } a && (TestE10Ablation & E10Ablation.NoPlannedCount) == 0 ? e with { Value = AmountNow(a.Of is { } of ? a with { Of = BoundToSource(of, sourceId) } : a, controller, sourceId, null, null) } : e;

    /// <summary>605.3b: a mana ability used while paying also rolls its dice; what the roll triggers waits for priority (603.3).</summary>
    private void RollWithMana(int player, ActivatedDef ab)
    {
        foreach (var e in ab.Effects.Where(e => e.Effect == CardEffect.RollDice)) RollDiceNow(player, e.Sides, Math.Max(1, e.Value));
    }

    /// <summary>How many permanents match a selector (JSON) whose "you" is <paramref name="you"/>, now (I21).</summary>
    private int CountMatching(string selectorJson, int sourceId, int you)
    {
        var sel = EffectHooks.ParseSelectorCached(selectorJson);
        var ctx = new SelectorContext(sourceId, you);
        return State.Battlefield.Count(id => State.Objects.TryGetValue(id, out var o) && Selectors.Matches(sel, Amounts.PermanentCandidate(o, State, Cards), ctx));
    }

    /// <summary>Test hook: one fact as another effect would log it (mana added, a permanent tapped or untapped), then play goes on.</summary>
    internal void TestFact(GameEvent fact, bool keepQuestion = false)
    {
        if (State.IsGameOver) return;
        Append(fact);
        if (keepQuestion) return;
        Pending = null; AutoAdvance();
    }
}
