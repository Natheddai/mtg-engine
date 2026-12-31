using System;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>0.3.51 (v0.35, walkthrough 2026-12-19-batch6b, D86): the runner's E6b pieces. An effect's own condition (`if`, 608.2c);
/// "the result" of the run's last roll, read from the logged DiceRolledEvent (706.2); a results table (706.3a): the row the result
/// selects is spliced into the run's remaining list, so a pause inside the row resumes with the same row (I18); untap a group.</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (Batch6bTests, one per new piece): `if` ignored; table row read one off; "the result" read from the
    /// natural face (ignoring TestDiceResultModifier); the table's row not spliced (no row runs); a resolution effect's 514.2 expiry skipped.</summary>
    [Flags] internal enum B6bAblation { None = 0, IfIgnored = 1, RowOffByOne = 2, ResultFromNatural = 4, SpliceDropped = 8, NoExpiry = 16 }
    internal B6bAblation TestB6bAblation { get; set; }
    /// <summary>TEST-ONLY stub of a result modifier (706.2: "the result" is the final result, after modifiers). The engine has no
    /// result modifiers yet; a test adds this to every result read through DiceResultOf.</summary>
    internal int TestDiceResultModifier { get; set; }

    /// <summary>706.2: the result of the roll logged at <paramref name="rollSeq"/> (its dice summed; tables take one die).</summary>
    private int DiceResultOf(int rollSeq)
    {
        for (int k = _log.Count - 1; k >= 0; k--)
            if (_log[k] is DiceRolledEvent d && d.Seq == rollSeq)
                return Numbers.Add(Numbers.Add(Numbers.Sum(d.Results), StackCopies.Off(StackCopies.Ablation.NothingAdded) ? 0 : d.Added ?? 0), (TestB6bAblation & B6bAblation.ResultFromNatural) != 0 ? 0 : TestDiceResultModifier);
        return 0;
    }

    /// <summary>608.2h: a computed amount of a running effect, read now: "the result" of the run's roll, the trigger object's stat
    /// (its last-known information if it left), else the ability's target.</summary>
    private int RunAmountNow(AbilityRun run, ComputedAmount a)
    {
        if (a.Kind == "destroyedThisWay") return DestroyedThisWay(run); // E9b
        if (a.Kind == "diceResult") return run.RollSeq is int rs ? Math.Max(0, DiceResultOf(rs)) : 0;
        if (a.Kind == "eventAmount") return Math.Max(0, run.EventAmount ?? 0); // E10: stamped when the trigger was queued (I7)
        if (a.Kind == "discardedThisWay") return run.DiscardedThisWay ?? 0; // E10
        if (a.Kind == "x") return Math.Max(0, Amounts.OfX(a, run.X)); // 107.3a (D96)
        int? tobj = a.Ref == "triggerObject" ? run.TriggerObject : run.Target is { Type: TargetType.Permanent } rt ? rt.Id : null;
        return AmountNow(a, run.Controller, run.SourceId, tobj, null, run.X);
    }

    /// <summary>608.2c: an effect's own condition, read as the effect is reached. `is`: the target is still on the battlefield and
    /// matches the selector (through the characteristics view, I21). `compare`: left at least right (INT entry for the Hammer:
    /// a trigger object that left reads its last-known power, 608.2h).</summary>
    private bool EffectIfHolds(AbilityRun run, EffectCondition c)
    {
        switch (c.Kind)
        {
            case "is":
                if (run.Target is not { Type: TargetType.Permanent } t || !State.Objects.TryGetValue(t.Id, out var o) || o.Zone != Zone.Battlefield) return false;
                return Selectors.Matches(EffectHooks.ParseSelectorCached(c.Selector!), Amounts.PermanentCandidate(o, State, Cards), new SelectorContext(run.SourceId, run.Controller));
            case "compare":
                int l = c.Left != null ? RunAmountNow(run, c.Left) : c.LeftN, r = c.Right != null ? RunAmountNow(run, c.Right) : c.RightN;
                return c.Op == "atLeast" && l >= r;
            case "resultBeats": // E10 (706.2): the roll's result against the event's amount (strictly greater), or the result on its own
                int res = RunAmountNow(run, c.Left!);
                return res > RunAmountNow(run, c.Right!) || res >= c.RightN;
            case ModesShape.GiftPromised: // 702.174k: the choice made as the spell was cast
                return run.GiftPromised;
            case UpToOne.ControlsEach: // D108
                return ControlsEachType(run.Controller, c.Selector!);
            case "enduringStory": // E10 (702.195b): read as this part resolves
                return State.Players[run.Controller].HasEnduringStory;
            default:
                return false;
        }
    }

    /// <summary>D86 (706.3a): after a roll, the rest of the run knows its Seq; with a results table, the row the result selects runs
    /// next, spliced in front of the rest of the list (one tail, so a pause inside the row resumes with the same row, I18). No row
    /// matches: nothing extra happens.</summary>
    private ReplacementTail AfterRoll(AbilityRun run, AbilityEffect e, int? rollSeq, ReplacementTail next)
    {
        if (rollSeq is not int seq || next is not AbilityEffectsTail t) return next;
        var r2 = t.Run with { RollSeq = seq };
        if (e.Results is { } rows && (TestB6bAblation & B6bAblation.SpliceDropped) == 0)
        {
            int res = DiceResultOf(seq) + ((TestB6bAblation & B6bAblation.RowOffByOne) != 0 ? 1 : 0);
            var row = rows.FirstOrDefault(rw => rw.Holds(res));
            if (row != null)
                return new AbilityEffectsTail(r2 with { Effects = row.Effects.Concat(t.Run.Effects.Skip(t.Next)).ToList() }, 0, t.Final);
        }
        return t with { Run = r2 };
    }

    /// <summary>701.26b: untap each permanent matching the group's selector now (battlefield order); an untapped one stays so.</summary>
    private void UntapGroupNow(AbilityRun run, AbilityEffect e)
    {
        var sel = EffectHooks.ParseSelectorCached(e.GroupSelector!);
        var ctx = new SelectorContext(run.SourceId, run.Controller);
        foreach (var id in State.Battlefield.ToArray())
            if (State.Objects.TryGetValue(id, out var o) && o.Tapped && Selectors.Matches(sel, Amounts.PermanentCandidate(o, State, Cards), ctx))
                Append(new ObjectTappedEvent(0, id, false));
    }
}
