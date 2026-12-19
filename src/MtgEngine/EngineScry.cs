using System;
using System.Collections.Immutable;
using System.Linq;
// 0.3.50 (v0.34, ruling ENGINE-2026-12-19-batch6a-part4; walkthrough 2026-12-18-batch6a-part2 §5): scry (701.22). One decision
// (ScryRequest, logged with its answer, I8), one library event (LibraryScriedEvent, I3-I5: the cards stay in the library). Only the
// scrying seat is asked and learns the cards (I24, P2); a preview never asks (the scry is a hidden read, DslVocabulary.ReadsHiddenOrRandom).
// No per-card code (I9).

namespace MtgEngine;

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablation (Batch6a4Tests): the answer's Bottom cards go back on top under Top (nothing reaches the bottom).</summary>
    internal static bool TestScryNothingToBottom;

    /// <summary>"Scry N" (701.22a) for the ability's controller (Word "you"). N 0 or less: no scry event (701.22b), nothing logged, no
    /// request. An empty library: the scry happens with nothing to look at (701.22d, 609.3), logged, no request. Otherwise the top
    /// min(N, library) cards (609.3: all of them when fewer) are asked about in one ScryRequest.</summary>
    private bool RunScryEffect(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        int p = run.Controller, n = e.Value;
        if (n <= 0 || !State.Players[p].IsAlive) return RunTail(next, null); // 701.22b
        var look = State.Players[p].Library.Take(n).ToImmutableArray();
        if (look.IsEmpty)
        {
            Append(new LibraryScriedEvent(0, p, n, ImmutableArray<int>.Empty, ImmutableArray<int>.Empty)); // 701.22d: still a scry
            return RunTail(next, null);
        }
        _effectChoice = new PendingEffectChoice(run, e, next, p);
        Pending = ScryRequestFor(run, e, p, look);
        return false;
    }

    private ScryRequest ScryRequestFor(AbilityRun run, AbilityEffect e, int p, ImmutableArray<int> look)
        => new(NextReq(), p, run.SourceId, e.Value, look, $"{Cards.Get(run.DefId).Name}: scry {e.Value} (701.22a)") { CardDefinitions = DefinitionsOf(look) };

    /// <summary>The answer: each looked-at card exactly once, in Top or Bottom. The cards are re-read from the live library (I18): the
    /// top min(N, library) cards now, which are the request's while nothing else happens in between.</summary>
    private SubmitResult SubmitScry(ScryRequest req, ScryResponse resp)
    {
        var ec = _effectChoice;
        if (ec == null || ec.Effect.Effect != CardEffect.Scry || ec.Player != req.PlayerIndex) return SubmitResult.Fail("No matching scry in progress (stale request).");
        var look = State.Players[ec.Player].Library.Take(ec.Effect.Value).ToImmutableArray();
        var top = resp.Top.IsDefault ? ImmutableArray<int>.Empty : resp.Top;
        var bottom = resp.Bottom.IsDefault ? ImmutableArray<int>.Empty : resp.Bottom;
        var all = top.AddRange(bottom);
        if (all.Distinct().Count() != all.Length) return SubmitResult.Fail("A card is named twice (701.22a: each card goes either on top or on the bottom).");
        foreach (int id in all) if (!look.Contains(id)) return SubmitResult.Fail($"Card #{id} is not one of the cards you are scrying.");
        if (all.Length != look.Length) return SubmitResult.Fail($"Put each of the {look.Length} card(s) either on top or on the bottom (701.22a).");
        _effectChoice = null;
        Pending = null;
        if (TestScryNothingToBottom) { top = top.AddRange(bottom); bottom = ImmutableArray<int>.Empty; }
        Append(new LibraryScriedEvent(0, ec.Player, ec.Effect.Value, top, bottom));
        RunTail(ec.Next, null);
        if (Pending != null || Paused()) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }
}
