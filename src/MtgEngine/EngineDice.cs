using System;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>0.3.30 (v0.23, ruling 348cdd9 slice 5; CR 706): rolling dice and "whenever you roll one or more dice".
/// A roll instruction (706.1: "roll N dS") is ONE event: its dice are drawn from the game's seeded stream and stated in a
/// DiceRolledEvent together with the stream's new state (I8, like a shuffle result), so replay reads them from the log. The natural
/// value is logged, and beside it the number an instruction adds to it (706.2, D116: DiceRolledEvent.Added); the result is both together, looked up in the results table (706.3). A roll is not a
/// replaceable event here (no replacement can apply to it today), so it is appended directly.</summary>
public sealed partial class GameEngine
{
    [Flags] internal enum DiceAblation { None = 0, TriggerPerDie = 1, IgnoreScope = 2, IgnoredCounts = 4 }
    /// <summary>TEST-ONLY ablations: one trigger per die instead of one per roll instruction; "you" read as "each";
    /// an ignored die counts.</summary>
    internal DiceAblation TestDiceAblation { get; set; }

    /// <summary>Roll `count` dice of `sides` sides for `player` as one instruction, then detect its triggers.</summary>
    // map: effect rollDice
    private int? RollDiceNow(int player, int sides, int count, int? added = null, string? forDef = null, int? forObject = null)
    {
        if (sides < 2 || count < 1 || !State.Players[player].IsAlive) return null; // a gone player rolls nothing (800.4a)
        var rng = State.Rng;
        int extra = ExtraDiceOf(player), all = Numbers.Add(count, extra);
        var results = ImmutableArray.CreateBuilder<int>(all);
        for (int i = 0; i < all; i++)
        {
            var (v, next) = rng.NextInt(sides);
            rng = next;
            results.Add(v + 1);
        }
        ImmutableArray<int>? ignored = null;
        if (extra > 0 && (TestDiceAblation & DiceAblation.IgnoredCounts) == 0) // 706.6: the lowest ones; which of several equal dice makes no difference
        {
            var low = results.Order().Take(extra).ToImmutableArray();
            foreach (int v in low) results.Remove(v);
            ignored = low;
        }
        var ev = Append(new DiceRolledEvent(0, player, sides, results.ToImmutable(), rng.S) { Ignored = ignored, Added = added, DefinitionId = forDef, SourceObjectId = forObject });
        DetectRollTriggers(player, ev.Seq, count);
        return ev.Seq; // 0.3.51 (v0.35, D86): the roll's Seq, so "the result" is read from the log
    }

    /// <summary>D109 (614.1a, 706.6; Wizards 2021-07-23): how many dice more a roll instruction of this player's rolls, and how many of the lowest are then ignored: the sum over the
    /// "extraDice" statics of the permanents that player controls. Nothing is looked at when no card of the game has one.</summary>
    private int ExtraDiceOf(int player)
    {
        if (!Cards.AnyExtraDice) return 0;
        int n = 0;
        foreach (var id in TokenGroups.MayHave(State, Cards, static d => d.RuleStatics != null))
            if (State.Objects.TryGetValue(id, out var o) && Ctl(o) == player)
                foreach (var rs in EffectHooks.EffectiveRuleStatics(o, State, Cards)) if (rs.Node == WholeStatics.ExtraDice) n = Numbers.Add(n, rs.N);
        return n;
    }

    /// <summary>Test and check-card hook: `player` rolls `count` dice of `sides` sides as one instruction (as an ability would).</summary>
    internal void TestRollDice(int player, int sides, int count = 1)
    {
        if (State.IsGameOver) return;
        RollDiceNow(player, sides, count);
        Pending = null;
        AutoAdvance(); // as TestSetLife: the queued triggers go on the stack
    }

    /// <summary>"Whenever you roll one or more dice" (706): one trigger per roll instruction however many dice it rolled, for each
    /// permanent whose controller rolled ("you") or for any roller ("each"; the draw rule, C0 F3).</summary>
    private void DetectRollTriggers(int roller, int rollSeq, int dice)
    {
        int result = DiceResultOf(rollSeq); // E10 (706.2; agreed with the user 2026-12-23): several dice: their results added up
        bool perDie = (TestDiceAblation & DiceAblation.TriggerPerDie) != 0;
        foreach (var id in TokenGroups.MayWatch(State, Cards, TriggerEvent.RollsDice))
        {
            if (!State.Objects.TryGetValue(id, out var o)) continue;
            int ctl = Ctl(o, StoredCtl.Triggers); // I23
            if (!Cards.TryGet(o.DefinitionId, out var def) || def == null) continue;
            foreach (var tr in EffectHooks.EffectiveTriggers(o, State, Cards))
            {
                if (tr.Source != null || tr.Event != TriggerEvent.RollsDice) continue;
                bool hit = tr.Scope == "each" || ctl == roller || (TestDiceAblation & DiceAblation.IgnoreScope) != 0;
                if (!hit) continue;
                for (int k = 0; k < (perDie ? dice : 1); k++)
                    QueueTrigger(ctl, def.Id, id, $"{def.Name} roll", tr.Effect, tr.EffectValue, rollSeq, EffectHooks.LastKnownOf(o, State, Cards),
                        tr.IfControls, delayedUntil: tr.DelayedUntilStep, targetPlayer: tr.TargetPlayer, requiresCommander: tr.RequiresCommander,
                        search: tr.Search, amount: tr.Amount, manaColor: tr.ManaColor, pump: tr.Pump, tokenId: tr.TokenId, targetSpec: tr.TargetSpec, optional: tr.Optional, condition: tr.Condition, eventAmount: UsesEventAmount(tr) ? result : null, ability: tr);
            }
        }
    }
}
