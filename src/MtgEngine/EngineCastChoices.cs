// Modes and gift (601.2b, 601.2c, 608.2b-c, 700.2, 702.174, 707.10; DECISIONS D95; walkthrough ENGINE-2026-12-24-modes-walkthrough). Every reader of what
// a spell on the stack targets or does goes through PartsOf: one part for each chosen mode, in printed order, each a definition with its own targets.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>The rest of a resolving spell's parts (608.2c): each chosen mode is a run of its own, so a pause in one resumes into the next (I18).</summary>
internal sealed record SpellPartsTail(ImmutableArray<AbilityRun> Rest, ReplacementTail Final) : ReplacementTail;

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (ModesTests): a copy forgets the choices; only the first chosen mode is run; the targets of every mode are judged
    /// by the first mode's rule; the gift is given after the other effects; the protected group is locked as the spell resolves; one lost target stops the whole spell.</summary>
    [Flags] internal enum ModesAblation { None = 0, CopyForgets = 1, FirstModeOnly = 2, OneRuleForAll = 4, GiftLast = 8, LockedShield = 16, BlockersLocked = 32, OneGoneStopsAll = 64 }
    internal ModesAblation TestModesAblation { get; set; }

    /// <summary>One chosen mode (or the whole of a spell without modes): the definition its targets and effects are read from, and its targets.</summary>
    private readonly record struct SpellPart(CardDefinition View, ImmutableArray<Target> Targets);

    /// <summary>The "as chosen" view of a spell (601.2b, 700.2f): never the printed card where a stack item is read.</summary>
    private static ImmutableArray<SpellPart> PartsOf(CardDefinition def, ImmutableArray<Target> targets, CastChoices? choices)
        => def.Modal is not { } modal ? ImmutableArray.Create(new SpellPart(AsCast(def, choices?.Way), targets))
            : choices?.Modes is not { } ms ? ImmutableArray<SpellPart>.Empty
            : ms.Select((m, i) => new SpellPart(modal.Modes[m].Spell!, choices.ModeTargets is { } mt ? mt[i] : ImmutableArray<Target>.Empty)).ToImmutableArray();

    // ------------------------------------------------------------------ what may be chosen (700.2a)
    /// <summary>700.2a: whether this mode can be chosen now: it needs no target, or a legal one exists.</summary>
    private bool ModeLegal(ModeDef m, int player, CardDefinition card, int sourceId)
        => !m.NeedsTargets || m.Spell is { AnyNumberOfTargets: true } || !(m.Spell != null ? LegalTargetOptions(m.Spell, player) : LegalTargetOptions(AbilityAsSpell(card, m.Ability!, sourceId), player)).IsEmpty;

    /// <summary>601.2c: whether the spell has enough legal targets for some way to cast it (its own, or as many modes as it must choose).</summary>
    private bool HasLegalTargets(CardDefinition def, int player)
        => def.Modal is { } modal ? modal.Modes.Count(m => ModeLegal(m, player, def, -1)) >= modal.Least
            : !def.NeedsTargets || def.AnyNumberOfTargets || !LegalTargetOptions(def, player).IsEmpty;

    /// <summary>700.2a, 602.2b: the same for an activated ability.</summary>
    private bool HasLegalMode(CardDefinition def, ActivatedDef ab, int sourceId, int player) => ab.Modal is not { } modal || modal.Modes.Any(m => ModeLegal(m, player, def, sourceId));

    private ChooseModesRequest ModesRequest(ModalDef modal, int player, CardDefinition def, int sourceId, int abilityIndex)
    {
        var opts = modal.Modes.Select((m, i) => new ModeOption(i, Describe.ModeText(def, m, Cards), ModeLegal(m, player, def, sourceId)) is { Legal: false } no ? no with { WhyNot = "no legal target (700.2a)" }
            : new ModeOption(i, Describe.ModeText(def, m, Cards), true)).ToImmutableArray();
        // "If you control a commander as you cast this spell, you may choose both instead" (anyone's commander, once: Wizards 2021-07-23)
        int most = modal.MostWithCommander > 0 && ControlsCommander(player) ? modal.MostWithCommander : modal.Most;
        return new ChooseModesRequest(NextReq(), player, sourceId, abilityIndex, modal.Least, Math.Min(most, opts.Count(o => o.Legal)), opts) { Cancelable = true, SpellObjectId = abilityIndex < 0 ? sourceId : null };
    }

    // ------------------------------------------------------------------ the announcement (601.2b-c)
    /// <summary>The next question of the cast in progress: modes, the way to pay, the gift, then each chosen mode's targets, then the costs.
    /// Everything is kept in _cast; nothing is logged before the commit (I15).</summary>
    private SubmitResult ContinueCastChoices(int player, int cardId, CardDefinition def)
    {
        var c = _cast!;
        if (def.Modal is { } modal && c.Modes == null) { Pending = ModesRequest(modal, player, def, cardId, -1); return SubmitResult.Success(); }
        if (!c.WayAsked)
        {
            c = _cast = c with { WayAsked = true };
            if (SpellChoice(player, cardId, def) is { } acq) { Pending = acq; return SubmitResult.Success(); } // E9a (118.9)
            c = _cast!;
        }
        if (def.GiftsCard && !c.GiftAsked)
        {
            var opponents = State.Players.Where(p => p.IsAlive && p.Index != player).Select(p => p.Index).ToImmutableArray();
            c = _cast = c with { GiftAsked = true };
            if (!opponents.IsEmpty) { Pending = new GiftRequest(NextReq(), player, cardId, "card", opponents) { Cancelable = true }; return SubmitResult.Success(); }
        }
        if (def.Cost is { X: > 0 } && c.X == null)
        {
            if (c.Alternative is null or Ways.Printed) { Pending = CastXRequest(player, cardId, def); return SubmitResult.Success(); }
            c = _cast = c with { X = 0 }; // 107.3b: any way that doesn't pay the mana cost: X can only be 0
        }
        if (def.Modal == null) return ChooseCastTargets(player, cardId, def, _cast!.Alternative);
        var modes = c.Modes!.Value; var by = c.ModeTargets;
        for (int i = by.Length; i < modes.Length; i++)
        {
            var view = def.Modal.Modes[modes[i]].Spell!;
            if (view.NeedsTargets)
            {
                var options = LegalTargetOptions(view, player);
                var (least, most) = TargetRange(view, options.Length, c.X);
                if (most > 0)
                {
                    _cast = c with { ModeTargets = by };
                    Pending = new TargetSelectionRequest(NextReq(), player, cardId, def.Id, view.TargetType, options) { Cancelable = true, Min = least, Max = most, Mode = modes[i] };
                    return SubmitResult.Success();
                }
            }
            by = by.Add(ImmutableArray<Target>.Empty);
        }
        var flat = CastChoices.Flat(by);
        _cast = c with { ModeTargets = by, Targets = flat, HasTargets = true };
        return ContinueCastCosts(player, cardId, def, flat);
    }

    /// <summary>601.2c for one mode's targets, judged by that mode's own rule. The same object may be chosen for two modes (115.3).</summary>
    private SubmitResult SubmitModeTargets(TargetSelectionRequest req, TargetSelectionResponse resp, CardDefinition def)
    {
        var c = _cast!;
        if (c.Modes is not { } modes || c.ModeTargets.Length >= modes.Length || modes[c.ModeTargets.Length] != req.Mode) return SubmitResult.Fail("No matching mode in progress (stale target request).");
        var view = def.Modal!.Modes[req.Mode!.Value].Spell!;
        if (view.AnyNumberOfTargets)
        {
            if (resp.Targets.Length > req.Max) return SubmitResult.Fail($"This mode of {def.Name} takes at most {req.Max} target(s).");
            if (resp.Targets.Distinct().Count() != resp.Targets.Length) return SubmitResult.Fail($"{def.Name}: the same target can't be chosen twice for one mode (115.3).");
        }
        else if (resp.Targets.Length != view.TargetsRequired) return SubmitResult.Fail($"This mode of {def.Name} needs exactly {view.TargetsRequired} target(s).");
        foreach (var t in resp.Targets) if (ValidateTarget(view, t, req.PlayerIndex) is string why) return SubmitResult.Fail(why);
        var by = c.ModeTargets.Add(resp.Targets);
        var flat = CastChoices.Flat(by);
        if (TotalCastCost(def, flat, req.PlayerIndex, req.HandCardId) is var cost && !CastAffordable(req.PlayerIndex, def, cost, out var pool, out var sources))
            return SubmitResult.Fail(CantPayMessage($"cast {def.Name} targeting {TargetsText(flat)}", cost, pool, sources));
        _cast = c with { ModeTargets = by };
        return ContinueCastChoices(req.PlayerIndex, req.HandCardId, def);
    }

    private SubmitResult SubmitModes(ChooseModesRequest req, ChooseModesResponse resp)
    {
        var picked = resp.Modes.IsDefault ? ImmutableArray<int>.Empty : resp.Modes;
        if (picked.Distinct().Count() != picked.Length) return SubmitResult.Fail("The same mode can't be chosen twice (700.2d).");
        if (picked.Length < req.Least || picked.Length > req.Most) return SubmitResult.Fail($"Choose {(req.Least == req.Most ? req.Least.ToString() : $"{req.Least} to {req.Most}")} mode(s), not {picked.Length} (700.2).");
        foreach (int m in picked)
        {
            if (m < 0 || m >= req.Options.Length) return SubmitResult.Fail($"Mode {m} is not offered.");
            if (!req.Options[m].Legal) return SubmitResult.Fail($"Mode {m} can't be chosen: {req.Options[m].WhyNot}");
        }
        var modes = picked.Sort(); // 608.2c: carried out in printed order, whatever order they were picked in
        if (req.SpellObjectId is int card)
        {
            if (_cast is not { } c || c.HandCardId != card) return SubmitResult.Fail("No matching cast in progress (stale mode request).");
            _cast = c with { Modes = modes };
            return ContinueCastChoices(req.PlayerIndex, card, Cards.Get(c.DefinitionId));
        }
        if (_activation is not { } a || a.SourceObjectId != req.SourceObjectId || a.AbilityIndex != req.AbilityIndex) return SubmitResult.Fail("No matching activation in progress (stale mode request).");
        if (!TryAbility(a.SourceObjectId, a.AbilityIndex, out _, out _, out var ab) || ab.Modal == null) return SubmitResult.Fail("That ability has no modes.");
        _activation = a with { Mode = modes[0], TargetsChosen = !ab.Modal.Modes[modes[0]].NeedsTargets };
        return ContinueActivationChoices();
    }

    private SubmitResult SubmitGift(GiftRequest req, GiftResponse resp)
    {
        if (_cast is not { } c || c.HandCardId != req.SpellObjectId) return SubmitResult.Fail("No matching cast in progress (stale gift request).");
        if (resp.Opponent is int o && !req.Opponents.Contains(o)) return SubmitResult.Fail($"Player {o} can't be promised the gift: choose an opponent, or nobody (702.174a).");
        _cast = c with { GiftTo = resp.Opponent };
        return ContinueCastChoices(req.PlayerIndex, c.HandCardId, Cards.Get(c.DefinitionId));
    }

    /// <summary>What the cast in progress puts on the stack item, or null for a spell with no such choice (old logs keep their bytes).</summary>
    private static CastChoices? ChoicesOf(PendingCast c) => c.Modes == null && c.GiftTo == null && c.X == null && c.EntersWith == null && c.Alternative is not (Ways.Overload or Ways.Flashback or Ways.Sneak) ? null
            : new CastChoices(c.Modes, c.Modes == null ? null : c.ModeTargets, c.GiftTo, c.X, c.Alternative is Ways.Overload or Ways.Flashback or Ways.Sneak ? c.Alternative : null) { EntersWith = c.EntersWith };

    /// <summary>800.4a: a player left while modes, the gift or a mode's targets were being chosen: asked again from the live state. A promised opponent
    /// who left can't be the choice any more (601.2b), so the cast goes back (734.1).</summary>
    private void RecheckChoicesAfterLeave(int left, DecisionRequest asked)
    {
        var c = _cast!;
        var def = Cards.Get(c.DefinitionId);
        if (c.GiftTo == left || (c.WayAsked ? !HasLegalTargets(AsCast(def, c.Alternative), asked.PlayerIndex) : !SomeWay(asked.PlayerIndex, c.HandCardId, def))
            || c.Modes is { } ms && ms.Any(m => !ModeLegal(def.Modal!.Modes[m], asked.PlayerIndex, def, -1))
            || !c.ModeTargets.IsDefaultOrEmpty && c.ModeTargets.Where((ts, i) => ts.Any(t => ValidateTarget(def.Modal!.Modes[c.Modes!.Value[i]].Spell!, t, asked.PlayerIndex) != null)).Any()) { _cast = null; Pending = null; return; }
        if (asked is GiftRequest) _cast = c with { GiftAsked = false };
        if (asked is AlternativeCostRequest) _cast = c with { WayAsked = false };
        ContinueCastChoices(asked.PlayerIndex, c.HandCardId, def);
    }

    // ------------------------------------------------------------------ resolution (608.2b-c)
    /// <summary>A spell with modes or a gift. 608.2b: each mode's targets are judged by that mode's own rule; if the spell has targets and every one, over all
    /// modes, is illegal, nothing happens (an untargeted mode and the gift included). Then the gift (702.174j), then the modes in printed order; a mode
    /// whose target is gone still does what needs none. State-based actions wait for the end (704.3).</summary>
    private void ResolveSpellParts(StackItem top, CardDefinition def)
    {
        var parts = PartsOf(def, top.Targets, top.Choices);
        var rule = (TestModesAblation & ModesAblation.OneRuleForAll) != 0 ? parts[0].View : null; // TEST-ONLY
        var legal = parts.Select(p => p.Targets.Where(t => IsTargetLegal(t, rule ?? p.View, top.ControllerIndex)).ToImmutableArray()).ToList();
        if (parts.Any(p => !p.Targets.IsEmpty) && legal.All(l => l.IsEmpty)
            || (TestModesAblation & ModesAblation.OneGoneStopsAll) != 0 && parts.Where((p, i) => !p.Targets.IsEmpty && legal[i].IsEmpty).Any()) { FizzleSpell(top); return; } // the second line: TEST-ONLY
        if (def.IsSpell && def.Replacements?.Count > 0) CreateSpellShields(top, def);
        var runs = ImmutableArray.CreateBuilder<AbilityRun>();
        for (int i = 0; i < parts.Length; i++)
        {
            var list = parts[i].View.SpellEffects ?? throw new InvalidOperationException($"{def.Id}: a mode without an effect list (the loader makes one for each)");
            Target? tgt = legal[i].IsEmpty ? null : legal[i][0];
            if (tgt == null && !parts[i].Targets.IsEmpty) list = list.Where(e => e.TargetsRequired == 0 && e.Word != "targetController").ToImmutableArray();
            runs.Add(new AbilityRun(top.StackId, top.ControllerIndex, top.SourceObjectId, def.Id, -1, tgt, null, list, AllTargets: parts[i].View.AnyNumberOfTargets ? legal[i] : null, GiftPromised: top.Choices?.GiftTo != null, X: top.Choices?.X));
            if ((TestModesAblation & ModesAblation.FirstModeOnly) != 0) break; // TEST-ONLY
        }
        if (top.Choices?.GiftTo is int to)
        {
            // 702.174e, j: "the chosen player draws a card", before the spell's other effects. A player who left draws nothing; the gift was still promised (702.174k, 609.3).
            var gift = new AbilityRun(top.StackId, to, top.SourceObjectId, def.Id, -1, null, null, new[] { new AbilityEffect(CardEffect.DrawCards, 1, 0, "", "you", null, "you") });
            if (State.Players[to].IsAlive) runs.Insert((TestModesAblation & ModesAblation.GiftLast) != 0 ? runs.Count : 0, gift);
        }
        int? shown = legal.SelectMany(l => l).Select(t => (int?)t.Id).FirstOrDefault();
        RunTail(new SpellPartsTail(runs.ToImmutable(), new ResolveSpellTail(top.SourceObjectId, top.StackId, "spell resolved", top.StackId, SpellOutcome.AbilityEffects, shown, null)), null);
    }
    private bool RunSpellParts(SpellPartsTail t)
        => t.Rest.IsEmpty ? RunTail(t.Final, null) : RunAbilityEffects(t.Rest[0], 0, t with { Rest = t.Rest.RemoveAt(0) });

    // ------------------------------------------------------------------ copies (707.10, 700.2g)
    /// <summary>707.10c: ask the copy's controller for new targets, one question for each targeted mode from st.Part on; a mode with no legal new target
    /// keeps its own. False when nothing is left to ask.</summary>
    private bool AskModalCopyTargets(PendingCopyChoice st, StackItem copied)
    {
        var def = Cards.Get(copied.DefinitionId); var modes = copied.Choices!.Modes!.Value;
        for (int i = st.Part; i < modes.Length; i++)
        {
            var view = def.Modal!.Modes[modes[i]].Spell!;
            int have = view.AnyNumberOfTargets ? copied.Choices.ModeTargets!.Value[i].Length : view.TargetsRequired; // 601.2c, 707.10c: as many as the original has
            if (!view.NeedsTargets || have == 0 || LegalTargetOptions(view, st.PlayerIndex) is var options && options.Length < have) continue;
            int id = NextReq();
            _pendingCopyChoice = st with { RequestId = id, Part = i, ByMode = st.ByMode ?? copied.Choices.ModeTargets, Count = have > 1 ? have : null };
            Pending = new ChooseCopyTargetsRequest(id, st.PlayerIndex, copied.StackId, copied.DefinitionId, options) { Mode = modes[i], Count = have > 1 ? have : null };
            return true;
        }
        return false;
    }

    /// <summary>One mode's answer: its new targets, or none to keep that mode's targets (INT-13); then the next mode, then the copy.</summary>
    private SubmitResult SubmitModalCopyTargets(PendingCopyChoice st, ChooseCopyTargetsResponse resp, StackItem copied)
    {
        var view = Cards.Get(copied.DefinitionId).Modal!.Modes[copied.Choices!.Modes!.Value[st.Part]].Spell!;
        var by = st.ByMode!.Value;
        if (!resp.Targets.IsEmpty)
        {
            if (resp.Targets.Length != (st.Count ?? 1)) return SubmitResult.Fail($"This mode of the copy needs exactly {st.Count ?? 1} target(s).");
            if (resp.Targets.Distinct().Count() != resp.Targets.Length) return SubmitResult.Fail("The same target can't be chosen twice for one mode (115.3).");
            foreach (var t in resp.Targets) if (ValidateTarget(view, t, st.PlayerIndex) is string why) return SubmitResult.Fail(why);
            by = by.SetItem(st.Part, resp.Targets);
        }
        Pending = null;
        var next = st with { ByMode = by, Part = st.Part + 1 };
        if (AskModalCopyTargets(next, copied)) return SubmitResult.Success();
        CommitStagedCopy(next, copied, CastChoices.Flat(by));
        if (Paused()) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>707.10, 700.2g, 702.174: a copy has the same modes, the same promised opponent, and its own targets for each mode.</summary>
    private CastChoices? CopiedChoices(StackItem copied, ImmutableArray<ImmutableArray<Target>>? byMode)
        => Uncast(Cwa(CastWaysAblation.CopyForgets) && copied.Choices is { Way: not null } noWay ? noWay with { Way = null } : (TestXAblation & XAblation.CopyForgets) != 0 && copied.Choices is { X: not null } noX ? noX with { X = 0 } : (TestModesAblation & ModesAblation.CopyForgets) != 0 ? null : byMode == null || copied.Choices == null ? copied.Choices : copied.Choices with { ModeTargets = byMode });
    /// <summary>D113: a copy of a spell isn't cast (707.10), so nothing it was cast by gives it a counter.</summary>
    private static CastChoices? Uncast(CastChoices? c) => c is { EntersWith: not null } ? c with { EntersWith = null } : c;

    // ------------------------------------------------------------------ the single pieces
    /// <summary>608.2h, 400.7: the creature "equipped creature" means as the ability resolves: the source's host now, or, if the source left the battlefield,
    /// the one it was last attached to; only while that same permanent is there.</summary>
    private int? EquippedCreatureNow(AbilityRun run)
        => State.Objects.TryGetValue(run.SourceId, out var s) && s.Zone == Zone.Battlefield ? EffectHooks.HostOf(s, State)?.Id : HostStillThere(run.SourceLki?.AttachedTo);

    /// <summary>615.1a, 611.2c, 615.7: "prevent all combat damage that would be dealt this turn to you and [group]": one entry, never used up. The group is
    /// read when damage would be dealt, so the entry carries its selector (I3).</summary>
    private void CreateYouAndGroupShield(AbilityRun run, AbilityEffect e)
    {
        string group = e.GroupSelector!;
        if ((TestModesAblation & ModesAblation.LockedShield) != 0) group = "{\"of\":\"permanent\",\"subtypes\":[\"none now\"]}"; // TEST-ONLY
        Append(new ReplacementCreatedEvent(0, new ReplacementEntry(State.NextReplacementId, run.SourceId, run.DefId, "damage", "each", null, null, "preventDamage", 0, false,
            ReplacementEngine.YouAndGroup, null, "untilEndOfTurn", null, false, _seq, 0, run.Controller, "combat", null, PreventAll: true, RecipientSelector: group)));
    }

    /// <summary>702.11c: a player with hexproof can't be the target of spells or abilities an opponent controls.</summary>
    private bool PlayerUntargetable(int player, int by) => player != by && player >= 0 && player < State.Players.Length && State.Players[player].HexproofThisTurn && !_asIfUnprotected;
}
