using System;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>0.3.29 (walkthrough 2026-12-03 §A, ruling 55a36c4 slice 4b): an optional effect's answer is pending. Run null: a
/// triggered ability's one effect (resolution re-enters `ResolveTop` on "yes"); else an activated ability's effect list at
/// EffectIndex, continuing to Final.</summary>
internal sealed record PendingOptional(int RequestId, int Player, int StackId, int EffectIndex, AbilityRun? Run, ReplacementTail? Final);

public sealed partial class GameEngine
{
    private PendingOptional? _optional;  // non-null iff Pending is an OptionalEffectRequest
    private int? _optionalAccepted;      // the stack item whose "you may" was just answered yes (consumed by ResolveTop's re-entry)

    /// <summary>Test/ValidateState accessor: the optional effect being asked about (stack id, effect index, player), if any.</summary>
    internal (int StackId, int EffectIndex, int Player)? StagedOptional => _optional != null ? (_optional.StackId, _optional.EffectIndex, _optional.Player)
        : _myriad != null ? (_myriad.StackId, 0, _myriad.Controller) : null; // 0.3.42 (§9): myriad's question

    /// <summary>TEST-ONLY ablations (OptionalEffectTests): never ask and always perform; ignore `ifYouDid`.</summary>
    [Flags] internal enum OptionalAblation { None = 0, NeverAsk = 1, IgnoreIfYouDid = 2 }
    internal OptionalAblation TestOptionalAblation { get; set; }

    /// <summary>603.5, 608.2d: the controller chooses as the effect is reached (one player, the ability's controller, 113.7a). The
    /// state is frozen until the answer: nothing of this effect has happened (I18: it reads live state afterwards).</summary>
    private void AskOptional(int player, int stackId, int effectIndex, string description, AbilityRun? run, ReplacementTail? final)
    {
        int rid = NextReq();
        _optional = new PendingOptional(rid, player, stackId, effectIndex, run, final);
        Pending = new OptionalEffectRequest(rid, player, stackId, effectIndex, description);
    }

    private SubmitResult SubmitOptionalEffect(OptionalEffectRequest req, OptionalEffectResponse resp)
    {
        if (_myriad is { } my && my.RequestId == req.RequestId) return SubmitMyriad(my, resp); // 0.3.42 (§9; 702.116a)
        if (_effectChoice is { Effect.Unless: not null } uc && uc.Run.StackId == req.SourceStackId) return SubmitUnless(uc, resp); // ward (118.12a)
        var st = _optional;
        if (st == null || st.RequestId != req.RequestId) return SubmitResult.Fail("No matching optional effect in progress (stale request).");
        _optional = null;
        Pending = null;
        if (st.Run == null)
        {
            // A triggered ability (one effect): "yes" resolves it as if it were not optional; "no" ends its resolution (608.2c:
            // nothing else of it remains), logged by the DecisionLoggedEvent that follows this handler (I8).
            if (resp.Use)
            {
                _optionalAccepted = st.StackId;
                try { ResolveTop(); } finally { _optionalAccepted = null; }
            }
            else RunTail(new ResolveTriggerTail(st.StackId, SpellOutcome.AbilityEffects), null);
        }
        else OptionalAnswered(st.Run, st.EffectIndex, resp.Use, st.Final!);
        if (Pending != null) return SubmitResult.Success(); // a later effect paused or asked again
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>An activated ability's optional effect at index i was answered (608.2c: the list continues in order). "No" skips
    /// it, and every following `ifYouDid` effect reads that ("if you do").</summary>
    private bool OptionalAnswered(AbilityRun run, int i, bool use, ReplacementTail final)
    {
        var r = run with { LastOptionalDeclined = !use };
        return use ? RunAbilityEffect(r, r.Effects[i], new AbilityEffectsTail(r, i + 1, final)) : RunAbilityEffects(r, i + 1, final);
    }

    /// <summary>The trigger's question, if it must be asked now (603.5). A1 (ruling 55a36c4): an ability whose targets are all
    /// illegal does nothing and asks nothing (608.2b), which the recheck before this ensures.</summary>
    private bool AskTriggerOptional(StackItem top, CardDefinition def)
    {
        if (!top.Optional || _optionalAccepted == top.StackId || (TestOptionalAblation & OptionalAblation.NeverAsk) != 0) return false;
        AskOptional(top.ControllerIndex, top.StackId, 0, $"{top.TriggerName ?? def.Name}: you may (603.5).", null, null);
        return true;
    }
}
