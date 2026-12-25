// One creature kept for each player, and one permanent chosen by each player (0.3.74, schema v0.46, DECISIONS D108; ruling ENGINE-2026-12-24-planeswalkers, slice 2):
// The Eternal Wanderer, Druid of Purification.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>Two listed shapes (manifest `abilityShapes`) that ask one question after another, keep the answers in the staged choice until the last one, and then do one thing at once.
/// Nothing chosen is a target. "allButChosen": for each player, the ability's controller chooses a creature that player controls; each player sacrifices the rest (701.21a). "chosenByEachPlayer":
/// starting with the ability's controller each player may choose a permanent of the group; every permanent chosen is destroyed (101.4b, 701.8).</summary>
internal static class EachPlayerChoice
{
    internal const string Since = DslVocabulary.Batch14Since, KeepShape = "sacrificeAllButOneEach", DestroyShape = "destroyChosenByEachPlayer", KeepWord = "allButChosen", DestroyWord = "chosenByEachPlayer";
    internal static IEnumerable<AbilityShapes.Shape> Shapes()
    {
        yield return new(KeepShape, "activated", Since, JsonDocument.Parse("[{\"node\":\"sacrifice\",\"target\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]},\"except\":{\"chosenForEachPlayer\":1}}]").RootElement.Clone());
        yield return new(DestroyShape, "triggered", Since, JsonDocument.Parse("[{\"node\":\"destroy\",\"target\":{\"mode\":\"chosen\",\"of\":\"permanent\",\"controller\":\"opponent\",\"anyTypes\":\"" + UpToOne.TypesToken + "\"},\"chosenBy\":\"eachPlayer\"}]").RootElement.Clone());
    }
    internal static ImmutableArray<AbilityEffect>? Lower(string name, JsonElement ef) => name switch
    {
        KeepShape => ImmutableArray.Create(new AbilityEffect(CardEffect.Sacrifice, 0, 0, "", null, null, KeepWord, GroupSelector: "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}")),
        DestroyShape => ImmutableArray.Create(new AbilityEffect(CardEffect.DestroyGroup, 0, 0, "", null, null, DestroyWord,
            GroupSelector: "{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"permanent\",\"anyTypes\":" + ef[0].GetProperty("target").GetProperty("anyTypes").GetRawText() + "}")),
        _ => null,
    };
    internal static bool Is(AbilityEffect e) => e.Word is KeepWord or DestroyWord;
    internal static string? Text(AbilityEffect e) => e.Word switch
    {
        KeepWord => "for each player, choose a creature that player controls. Each player sacrifices all creatures they control not chosen this way",
        DestroyWord => $"starting with you, each player may choose {Describe.ANoun(EffectHooks.ParseSelectorCached(e.GroupSelector!) with { Controller = null }, false)} you don't control. Destroy each permanent chosen this way",
        _ => null,
    };
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (EachPlayerChoiceTests): the sacrifices are one event after another; a choice is lost when somebody leaves;
    /// a creature chosen for one player answers for whoever controls it now.</summary>
    [Flags] internal enum EachChoiceAblation { None = 0, OneByOne = 1, ForgetOnLeave = 2, ForAnyone = 4 }
    internal static EachChoiceAblation TestEachChoiceAblation { get; set; }

    /// <summary>Asks the next question that is still open, or acts. Worked out afresh each time from the answers so far and the state now, so a player who leaves needs no rule of its own (800.4a):
    /// a kept creature that left with them is no answer any more, and nobody is asked about a player who is gone. A creature that goes back to its owner as they leave was chosen for them and not for
    /// its owner: it stays, and its owner is still asked about (D109).</summary>
    private bool RunEachPlayerChoice(PendingEffectChoice ec, DecisionRequest? asked = null)
    {
        var (run, e, next) = (ec.Run, ec.Effect, ec.Next);
        if (!AliveCheck(run.Controller)) return RunTail(next, null);
        bool keep = e.Word == EachPlayerChoice.KeepWord;
        var group = GroupNow(run, e.GroupSelector!);
        bool Here(int id) => State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield;
        var chosenFor = keep ? ec.ChosenFor.Where((_, i) => Here(ec.Chosen[i])).ToImmutableArray() : ec.ChosenFor;
        var chosen = ec.Chosen.Where(Here).ToImmutableArray();
        bool Ask(int player, int? forPlayer, IEnumerable<int> options)
        {
            var opts = options.ToImmutableArray();
            _effectChoice = ec with { Chosen = chosen, ChosenFor = chosenFor, Player = player };
            Pending = asked is ChooseObjectsRequest q && q.PlayerIndex == player && q.ForPlayer == forPlayer && q.Options.SequenceEqual(opts) && (q.Earlier ?? ImmutableArray<int>.Empty).SequenceEqual(keep ? ImmutableArray<int>.Empty : chosen) ? q
                : new ChooseObjectsRequest(NextReq(), player, run.SourceId, 1, opts, keep ? $"{Cards.Get(run.DefId).Name}: choose the creature that {(forPlayer == player ? "you keep" : State.Players[forPlayer!.Value].Name + " keeps")}; that player sacrifices the rest."
                    : $"{Cards.Get(run.DefId).Name}: you may choose a permanent to destroy.") { Min = keep ? null : 0, ForPlayer = forPlayer, Earlier = keep || chosen.IsEmpty ? null : chosen };
            return false;
        }
        for (int k = 0; k < State.Players.Length; k++)
        {
            int p = (run.Controller + k) % State.Players.Length;
            if (!State.Players[p].IsAlive) continue;
            if (!keep) { if (!group.Any()) break; if (!ec.Answered.Contains(p)) return Ask(p, null, group); continue; }
            var theirs = group.Where(id => Ctl(State.Objects[id], StoredCtl.Actions) == p).ToList();
            if (theirs.Count == 0 || theirs.Any(id => chosen.Where((c, i) => c == id && (chosenFor[i] == p || (TestEachChoiceAblation & EachChoiceAblation.ForAnyone) != 0)).Any())) continue;
            if (theirs.Count > 1) return Ask(run.Controller, p, theirs);
            chosen = chosen.Add(theirs[0]); chosenFor = chosenFor.Add(p); // the only one: kept, unasked
        }
        if (!keep) // the same permanent may have been chosen twice; indestructible ones stay (702.12b)
            return RunDestroyGroup(run with { AllTargets = chosen.Distinct().Select(id => new Target(TargetType.Permanent, id)).ToImmutableArray() }, e with { Word = "targets" }, next);
        var sources = new HashSet<int>(State.ReplacementEffects.Select(r => r.SourceObjectId)); // as in RunDestroyGroup: a creature that replaces moves goes last
        var gone = group.Where(id => !chosen.Contains(id)).OrderBy(id => sources.Contains(id) ? 1 : 0).ToImmutableArray();
        if (gone.IsEmpty) return RunTail(next, null);
        bool together = gone.Length > 1 && _group == null && (TestEachChoiceAblation & EachChoiceAblation.OneByOne) == 0;
        if (together) OpenGroup("sacrifice", State, gone.ToImmutableHashSet());
        ContinueMoves(gone.Select(id => new MoveIntent(id, Zone.Graveyard, run.StackId < 0 ? null : run.StackId, "sacrificed", null, false, false, null)).ToImmutableArray(), together ? new CloseGroupTail("sacrifice", next) : next);
        return !Paused();
    }

    private SubmitResult SubmitEachPlayerChoice(PendingEffectChoice ec, ChooseObjectsRequest req, ChooseObjectsResponse resp)
    {
        if (resp.Chosen.IsDefault || resp.Chosen.Length > req.Count || resp.Chosen.Length < (req.Min ?? req.Count)) return SubmitResult.Fail(req.Min == null ? $"Choose exactly {req.Count}." : $"Choose {req.Min} or {req.Count}.");
        foreach (var id in resp.Chosen)
            if (!req.Options.Contains(id)) return SubmitResult.Fail($"Object {id} is not one you can choose.");
        _effectChoice = null;
        Pending = null;
        RunEachPlayerChoice(ec with { Chosen = ec.Chosen.AddRange(resp.Chosen), Answered = ec.Answered.Add(req.PlayerIndex), ChosenFor = req.ForPlayer is int f ? ec.ChosenFor.AddRange(resp.Chosen.Select(_ => f)) : ec.ChosenFor });
        if (Pending != null || Paused()) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>800.4a: with the ability's controller the ability has left; else the questions still open are asked again. True when the staged tail ran.</summary>
    private bool EachPlayerChoiceAfterLeave(PendingEffectChoice ec, DecisionRequest? asked, int leaver)
    {
        _effectChoice = null;
        if (ec.Run.Controller == leaver) { RunTail(ec.Next, null); return true; }
        RunEachPlayerChoice((TestEachChoiceAblation & EachChoiceAblation.ForgetOnLeave) != 0 ? ec with { Chosen = ImmutableArray<int>.Empty, ChosenFor = ImmutableArray<int>.Empty } : ec, asked);
        return Pending == null;
    }
}
