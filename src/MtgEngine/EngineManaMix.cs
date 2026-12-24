// "Add X mana in any combination of colors" (106.1, 605.3b; DECISIONS D102; Klauth, Crucible of the Spirit Dragon): one question for the whole amount, one pile (or
// plain mana) for each colour chosen, all with the ability's own restriction and keeping (EngineManaTags.PileFor).
using System;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

public sealed partial class GameEngine
{
    // map: effect addMana
    private bool RunManaMix(AbilityRun run, AbilityEffect e, ImmutableArray<ManaColor> colors, ReplacementTail next)
    {
        if (e.Value <= 0) return RunTail(next, null); // 107.1b: no mana, nothing to choose
        if (colors.Length == 1) { Append(new ManaAddedEvent(0, run.Controller, colors[0], e.Value, PileFor(e, run.DefId, run.AbilityIndex, run.SourceId))); return RunTail(next, null); }
        _manaChoice = new PendingManaChoice(run, e, next);
        Pending = new ChooseManaMixRequest(NextReq(), run.Controller, run.SourceId, run.AbilityIndex, e.Value, colors, $"{Cards.Get(run.DefId).Name}: add {e.Value} mana in any combination of these colors.");
        return false;
    }

    private SubmitResult SubmitManaMix(ChooseManaMixRequest req, ChooseManaMixResponse resp)
    {
        if (_manaChoice is not { } mc || mc.Run.SourceId != req.SourceObjectId || mc.Run.AbilityIndex != req.AbilityIndex) return SubmitResult.Fail("No matching mana choice in progress (stale request).");
        var mana = resp.Mana.IsDefault ? ImmutableArray<ManaAmount>.Empty : resp.Mana;
        if (mana.FirstOrDefault(m => !req.Colors.Contains(m.Color)) is { } not) return SubmitResult.Fail($"{not.Color} is not one of the colors offered.");
        if (mana.Any(m => m.Count < 0) || mana.Select(m => m.Color).Distinct().Count() != mana.Length) return SubmitResult.Fail("Name each color once, with how much of it.");
        if (mana.Sum(m => (long)m.Count) != req.Amount) return SubmitResult.Fail($"The colors must add up to {req.Amount} mana, not {mana.Sum(m => (long)m.Count)}.");
        _manaChoice = null;
        Pending = null;
        var tag = PileFor(mc.Effect, mc.Run.DefId, mc.Run.AbilityIndex, mc.Run.SourceId);
        foreach (var c in req.Colors) if (mana.FirstOrDefault(m => m.Color == c) is { Count: > 0 } one) Append(new ManaAddedEvent(0, req.PlayerIndex, c, one.Count, tag));
        RunTail(mc.Next, null);
        if (Pending != null) return SubmitResult.Success(); // a later effect paused or asked again
        AutoAdvance();
        return SubmitResult.Success();
    }
}
