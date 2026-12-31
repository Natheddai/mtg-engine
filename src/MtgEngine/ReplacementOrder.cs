using System;
using System.Collections.Generic;
using System.Linq;
// 616.1 interactive replacement ordering: propose/commit split support.
// The staged payload carries INPUTS ONLY (candidate ids in deterministic
// timestamp-then-id presentation order + the base-event intent + the
// caller tail/remainder needed to continue). The Apply pass, the committed
// main event, and every follow-up read run at resume time against live state.
using System.Collections.Immutable;

namespace MtgEngine;

/// <summary>What runs after the resumed event commits (data, never a closure).
/// Tails are threaded down through pausable calls; loop remainders are staged
/// up by the loop when it observes a pause.</summary>
internal abstract record ReplacementTail
{
    /// <summary>Whether this tail runs when the event was skipped on the fast
    /// path (no pause): resolution markers and priority resets still happen;
    /// a cast announcement does not (the spell never reached the stack).</summary>
    public virtual bool RunOnSkip => true;

    /// <summary>Whether this tail applies to the committed main event (a cast
    /// announcement needs the move to have actually landed on the stack).</summary>
    public virtual bool AppliesTo(GameEvent? main) => true;
}
internal sealed record NoTail : ReplacementTail
{
    public static readonly NoTail Instance = new();
}
/// <summary>D125 (616.1f): what a loop still has to do, carried as the tail of the event that replaces its last one, so that a second question of order finds it.</summary>
internal sealed record RemainderTail(ReplacementRemainder After) : ReplacementTail;
/// <summary>Land play tail: maybe a LandPlayedEvent (when the resumed move
/// actually landed on the battlefield) + the mover regains priority.</summary>
internal sealed record PlayLandTail(int PlayerIndex) : ReplacementTail
{
    /// <summary>D110 (608.2g): the rest of the ability during whose resolution the land was played, instead of a priority reset.</summary>
    public ReplacementTail? Then { get; init; }
}
/// <summary>Mana-payment tail: the cast announcement (hand->stack move was the
/// paused event) + caster priority.</summary>
internal sealed record CastTail(int StackId, int Controller, string DefinitionId, int StackObjectId, ImmutableArray<Target> Targets, bool AsAdventure = false, bool FromCommandZone = false, ImmutableArray<string> ManaRiders = default) : ReplacementTail
{
    public CastChoices? Choices { get; init; } // 601.2b (D95)
    public ImmutableArray<SpentRider> SpentRiders { get; init; } = default; // D97 (106.6a): one for each spent mana whose rider has effects
    /// <summary>D100 (608.2g): the rest of the list during whose resolution this was cast. It runs whether or not the card reached the stack, instead of a priority reset.</summary>
    public ReplacementTail? Then { get; init; }
    public bool Landed(GameEvent? main) => main is ObjectMovedZoneEvent mv && mv.NewObject.Zone == Zone.Stack && mv.NewObject.Id == StackObjectId;
    public override bool RunOnSkip => Then != null && (GameEngine.TestCastFreeAblation & GameEngine.CastFreeAblation.RestLost) == 0; // replaced cast never reaches the stack: no announcement
    public override bool AppliesTo(GameEvent? main) => RunOnSkip || Landed(main);
}
/// <summary>Spell-resolution tail. SpellObjectIdToMove is the spell's own
/// stack->graveyard (or cease) move when it has NOT run yet; null when the
/// paused event already was that move (Counter's second move, tail-of-tail).</summary>
internal sealed record ResolveSpellTail(int? SpellObjectIdToMove, int? MoveCauseStack, string MoveReason,
    int StackId, SpellOutcome Outcome, int? TargetObjectId, int? TargetStackId) : ReplacementTail;
/// <summary>F (CR 716.3d): wraps the resolution tail of an Adventure spell's stack-to-exile move. When the committed move put
/// that spell's card into exile, grant its controller the play permission for the new exile object, then run Inner. A
/// replacement that sent it elsewhere (or skipped the move) grants nothing. Read at commit, fresh at resume (I18).</summary>
internal sealed record AdventureExileTail(int Controller, int SpellObjectId, ReplacementTail Inner) : ReplacementTail
{
    public override bool RunOnSkip => Inner.RunOnSkip;
}
/// <summary>Triggered-ability tail: just the resolution marker (no spell move).</summary>
internal sealed record ResolveTriggerTail(int StackId, SpellOutcome Outcome) : ReplacementTail;
/// <summary>Draw-step tail: the drawer holds priority after their draw.</summary>
internal sealed record DrawPhaseTail(int Holder) : ReplacementTail;

/// <summary>How to continue a multi-event operation after the paused event commits.</summary>
internal abstract record ReplacementRemainder;
/// <summary>SubmitBottom/SubmitDiscard/Counter: run each remaining move, then Tail. J (ruling a47c668 A1): Batch is non-null
/// for a simultaneous list (a search's moves): the new ids of the earlier moves in the list that entered the battlefield
/// (read from their committed events), excluded from every later move's replacement view (GameEngine.BeforeBatch).</summary>
internal sealed record MoveListRemainder(ImmutableArray<MoveIntent> RemainingMoves, ReplacementTail Tail, ImmutableArray<int>? Batch = null) : ReplacementRemainder;
/// <summary>D125: a loop inside a loop paused (the two cards drawn instead of one player's damage): First, the inner one's rest, then the outer one's.</summary>
internal sealed record BothRemainders(ReplacementRemainder First, ReplacementRemainder Then) : ReplacementRemainder;
/// <summary>D125: the paused event's own tail, when a loop's rest comes after it.</summary>
internal sealed record TailRemainder(ReplacementTail Tail) : ReplacementRemainder;
/// <summary>DrawN: run this many more draws for this player, then Tail. ExcludedIds and Depth: the replacements already applied to the event these draws came from (614.5).</summary>
internal sealed record DrawListRemainder(int DrawPlayer, int DrawsLeft, ReplacementTail Tail, ImmutableArray<int>? ExcludedIds = null, int Depth = 0) : ReplacementRemainder;
/// <summary>Wrath-style mass destroy: recompute victims live and continue, then the fixed tail.</summary>
internal sealed record MassDestroyRemainder(int StackId, int SpellObjectId) : ReplacementRemainder;
/// <summary>Fixed player-set damage: damage each remaining player, then Tail.</summary>
internal sealed record DamageSetRemainder(int SourceId, int SourceController, int Amount, int? CauseStack,
    ImmutableArray<int> RemainingPlayers, ReplacementTail Tail, ImmutableArray<int>? RemainingObjects = null) : ReplacementRemainder; // G1: then these permanents
/// <summary>Fixed player-set life loss: each remaining player loses Amount, then Tail.</summary>
internal sealed record LifeSetRemainder(int Amount, ImmutableArray<int> RemainingPlayers, ReplacementTail Tail) : ReplacementRemainder;
/// <summary>Combat damage: continue the emission loops from these coordinates
/// (recompute order/power/lethal live at resume — state is frozen while
/// pending, so live recompute equals pause-time values plus committed damage).</summary>
internal sealed record CombatRemainder(bool FirstStrikeStep, ImmutableArray<int> AttackerIds,
    int AttackerIdx, int BlockerIdx, int RemainingPower, bool InBlockersBack, int BlockerBackIdx) : ReplacementRemainder;
/// <summary>D1 Part C (704.3): the remaining member moves of one state-based-action batch (rule text per member), then the
/// batch end (deferred source retirements, then the losses in seat order). S0 and the member set are engine memory
/// (`GameEngine._sbaBatch`), alive only across this batch's own 616.1 pauses, like the INT-1 mark.</summary>
internal sealed record SbaBatchRemainder(ImmutableArray<(int ObjectId, string Reason)> RemainingMoves,
    ImmutableArray<(int PlayerIndex, string Reason)> Losers) : ReplacementRemainder;
/// <summary>Counter's second move (the first already committed pre-pause).</summary>
internal sealed record CounterSecondMoveRemainder(MoveIntent Second, ReplacementTail Tail) : ReplacementRemainder;
/// <summary>Instead production (CR 614): emit the substituted draw/life events
/// through the pausable paths, or the token sink via CreateTokens, with the
/// 614.5 chain exclusion, with the wrapped tail/remainder as its tail. Depth rides
/// along for the fail-hard cap.</summary>
internal sealed record InsteadEmissionRemainder(ReplacementEmission Emission, ReplacementTail Tail,
    ReplacementRemainder? After) : ReplacementRemainder;

/// <summary>One zone move's intent (rebuilt fresh at resume; no Seq, no outcome).</summary>
internal sealed record MoveIntent(int OldObjectId, Zone ToZone, int? CauseStack, string Reason,
    int? ControllerOverride, bool Tapped, bool ToTop, CopyIntent? Copy);
/// <summary>The copiable values of a permanent (707.2): the card it ultimately is, less the exceptions gathered along the chain of copies (707.9b).</summary>
internal sealed record CopyIntent(string CopiedDefId, List<string> ExceptKeywords, List<string> ExceptTypes, List<string>? ExceptSupertypes = null)
{
    internal CopyEntry Entry(int id, int objectId, int seq)
        => new(id, objectId, CopiedDefId, ExceptKeywords.ToImmutableOrNull(), ExceptTypes.ToImmutableOrNull(), seq, ExceptSupertypes is { Count: > 0 } s ? s.ToImmutableArray() : null);
}

/// <summary>Staged 616.1 choice: inputs only. The base event is rebuilt from
/// the Resume at answer time; the Apply pass runs then, in the chosen order.
/// ExcludedIds/Depth thread the 614.5 chain exclusion through nested
/// instead-emissions (empty/zero for ordinary events).</summary>
internal abstract record ReplacementResume(
    int RequestId,
    int AffectedPlayer,
    string Description,
    ImmutableArray<int> CandidateIds,
    ReplacementTail Tail,
    ReplacementRemainder? Remainder,
    ImmutableArray<int> ExcludedIds,
    int Depth)
{
    /// <summary>CZ part B (903.9b): the 616.1 order once chosen (null: the 0/1-candidate pass, as on the fast path), and the
    /// owner's 903.9b answers so far. Inputs only: each answer re-runs the pass from the rebuilt base event (I18).</summary>
    public ImmutableArray<int>? Order { get; init; }
    public ImmutableArray<bool> CommanderAnswers { get; init; } = ImmutableArray<bool>.Empty;
    /// <summary>0.3.38 (D71): the entry choices answered so far (EntryChoiceResponse.Choice), re-read by every re-run of the pass (I18).</summary>
    public ImmutableArray<string> EntryAnswers { get; init; } = ImmutableArray<string>.Empty;
    /// <summary>0.3.42 (D76) for damage, 0.3.44 (D79, O-26) for draws, life changes and non-entry moves: the 616.1 orders answered so
    /// far for this event, in the order they were asked; the step loop re-runs from the rebuilt base event with all of them (I18).</summary>
    public ImmutableArray<DamageOrder> Orders { get; init; } = ImmutableArray<DamageOrder>.Empty;
    /// <summary>0.3.44 (D79): staged by the step loop (a draw, life change or non-entry move with no entry or 903.9b context), so its
    /// resume runs the step loop, not the one-order pass.</summary>
    public bool Stepped { get; init; }
}
internal sealed record MoveResume(
    int RequestId, int AffectedPlayer, string Description, ImmutableArray<int> CandidateIds,
    ReplacementTail Tail, ReplacementRemainder? Remainder,
    ImmutableArray<int> ExcludedIds, int Depth,
    int OldObjectId, Zone ToZone, int? CauseStack, string Reason,
    int? ControllerOverride, bool Tapped, bool ToTop, CopyIntent? Copy, int PostEnterCounters,
    ImmutableArray<int>? Batch = null) // J A1: the paused move's simultaneous batch (earlier entrants), null outside one
    : ReplacementResume(RequestId, AffectedPlayer, Description, CandidateIds, Tail, Remainder, ExcludedIds, Depth)
{
    /// <summary>D109: the move's LibraryBeneath.</summary>
    public int? Beneath { get; init; }
}
internal sealed record DrawResume(
    int RequestId, int AffectedPlayer, string Description, ImmutableArray<int> CandidateIds,
    ReplacementTail Tail, ReplacementRemainder? Remainder,
    ImmutableArray<int> ExcludedIds, int Depth,
    int DrawPlayer)
    : ReplacementResume(RequestId, AffectedPlayer, Description, CandidateIds, Tail, Remainder, ExcludedIds, Depth);
internal sealed record DamageResume(
    int RequestId, int AffectedPlayer, string Description, ImmutableArray<int> CandidateIds,
    ReplacementTail Tail, ReplacementRemainder? Remainder,
    ImmutableArray<int> ExcludedIds, int Depth,
    int SourceId, int SourceController, int Amount, int? RecipPlayer, int? RecipObj,
    bool IsCombat, int LifeGained, bool Deathtouch, int? CauseStack)
    : ReplacementResume(RequestId, AffectedPlayer, Description, CandidateIds, Tail, Remainder, ExcludedIds, Depth);
internal sealed record LifeResume(
    int RequestId, int AffectedPlayer, string Description, ImmutableArray<int> CandidateIds,
    ReplacementTail Tail, ReplacementRemainder? Remainder,
    ImmutableArray<int> ExcludedIds, int Depth,
    int LifePlayer, int LifeNewLife)
    : ReplacementResume(RequestId, AffectedPlayer, Description, CandidateIds, Tail, Remainder, ExcludedIds, Depth);

/// <summary>Engine-memory staging slot (mutable container of immutable data).
/// Null whenever no ReplacementOrderRequest (or 903.9b CommanderZoneChoiceRequest, part B) is pending; discarded by LeavePlayer.</summary>
internal sealed class PendingReplacementSlot
{
    public ReplacementResume Resume;
    public PendingReplacementSlot(ReplacementResume resume) { Resume = resume; }

    /// <summary>Attach a loop remainder after the loop observes a pause
    /// (base staging was already set by the pausing primitive). D125: what is staged already comes from inside the loop's step and
    /// runs first; no caller means to replace it (each starts its step without a tail of its own).</summary>
    public void SetRemainder(ReplacementRemainder r)
    {
        if (!GameEngine.Off(GameEngine.InsteadChainAblation.InnerRestLost))
        {
            if (Resume.Remainder is { } first) r = new BothRemainders(first, r);
            else if (Resume.Tail is not NoTail) r = new BothRemainders(new TailRemainder(Resume.Tail), r);
        }
        Resume = Resume switch
        {
            MoveResume m => m with { Remainder = r },
            DrawResume d => d with { Remainder = r },
            DamageResume g => g with { Remainder = r },
            LifeResume l => l with { Remainder = r },
            _ => throw new InvalidOperationException("bad replacement resume"),
        };
    }
}

/// <summary>Staged copy-target choice (inputs only): the resolving spell's
/// stack/object ids + the copied spell's stack id/def + the caller tail.
/// Nothing committed at stage time (no Seq consumed); resume commits the
/// SpellCopiedEvent with the chosen targets, then runs the tail exactly once.</summary>
internal sealed record PendingCopyChoice(int RequestId, int PlayerIndex, int TwincastStackId, int TwincastSourceObjectId, int CopiedStackId, string CopiedDefinitionId, ReplacementTail Tail)
{
    /// <summary>A modal spell's copy: the mode being asked (its place among the chosen ones) and the targets of each so far.</summary>
    public int Part { get; init; }
    public ImmutableArray<ImmutableArray<Target>>? ByMode { get; init; }
    public int? Count { get; init; } // D96: how many targets this question wants, when more than one
    /// <summary>D116: a spell that copies a spell (above), or an effect in a list: a copy of anything on the stack, or new targets for it (EngineStackCopies.cs).</summary>
    public StackCopies.Ask Kind { get; init; }
}

internal static class ReplacementOrderSupport
{
    /// <summary>Affected player per event kind (616.1: the affected player or controller chooses): the player who
    /// orders. Damage to a permanent -> its controller; moves -> moved
    /// object's controller; draws/life -> the player.</summary>
    public static int AffectedPlayerOf(GameEvent proposed, GameState state, CardDatabase cards)
        => proposed switch
        {
            CardDrawnEvent dw => dw.PlayerIndex,
            LifeChangedEvent lf => lf.PlayerIndex,
            DamageDealtEvent dd => dd.RecipientPlayerIndex
                ?? (dd.RecipientObjectId.HasValue && state.Objects.TryGetValue(dd.RecipientObjectId.Value, out var o)
                    ? EffectHooks.Ctl(o, state, cards, StoredCtl.Replacement) : dd.SourceController), // I23 (616.1)
            ObjectMovedZoneEvent mv => state.Objects.TryGetValue(mv.OldObjectId, out var o)
                ? EffectHooks.Ctl(o, state, cards, StoredCtl.Replacement) : mv.LastKnown.ControllerIndex, // I23 (616.1)
            _ => 0,
        };

    /// <summary>Short deterministic summary for the request description.</summary>
    public static string DescribeProposed(GameEvent proposed, GameState state, CardDatabase cards)
        => proposed switch
        {
            CardDrawnEvent dw => $"a draw for {state.Players[dw.PlayerIndex].Name}",
            LifeChangedEvent lf => $"a life change for {state.Players[lf.PlayerIndex].Name}",
            DamageDealtEvent dd when dd.RecipientPlayerIndex.HasValue
                => $"{dd.Amount} damage to {state.Players[dd.RecipientPlayerIndex.Value].Name}",
            DamageDealtEvent dd when dd.RecipientObjectId.HasValue
                && state.Objects.TryGetValue(dd.RecipientObjectId.Value, out var o)
                => $"{dd.Amount} damage to a permanent controlled by {state.Players[EffectHooks.Ctl(o, state, cards, StoredCtl.Replacement)].Name}",
            DamageDealtEvent => "damage",
            ObjectMovedZoneEvent mv when mv.FromZone == Zone.Battlefield && mv.NewObject.Zone == Zone.Graveyard
                => "a death",
            ObjectMovedZoneEvent mv => $"a zone change ({mv.FromZone}->{mv.NewObject.Zone})",
            _ => "an event",
        };
}
