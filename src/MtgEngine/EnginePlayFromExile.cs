using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>Playing cards from exile (D99; walkthrough play-from-exile §2-§5): the DSL shapes the loader and the checker share.</summary>
internal static class PlayFromExile
{
    internal const string Since = DslVocabulary.Batch11Since, Node = "exileTop", DelayedNode = "delayed", At = "yourNextEndStep";
    /// <summary>How long the exiled cards may be played (`play`): this turn, until the end of your next turn, until your next end step.</summary>
    internal const string ThisTurn = "untilEndOfTurn", NextTurnEnd = "untilEndOfYourNextTurn", NextEndStep = "untilYourNextEndStep";
    internal static readonly string[] Durations = { ThisTurn, NextTurnEnd, NextEndStep };

    /// <summary>The words of `play` as a player reads them, before "you may play ...".</summary>
    internal static string Words(string play) => play switch { ThisTurn => "until end of turn", NextTurnEnd => "until the end of your next turn", _ => "until your next end step" };

    /// <summary>`delayed` as built (603.7a-c): "at the beginning of your next end step, this deals N damage to each opponent for each of those cards that are still
    /// exiled": exactly one damage effect; the count is of the cards the list's exileTop took.</summary>
    internal static AbilityEffect? DelayedOf(JsonElement e, out string? why)
    {
        static bool Keys(JsonElement o, params string[] ks) => o.ValueKind == JsonValueKind.Object && o.EnumerateObject().Count() == ks.Length && ks.All(k => o.TryGetProperty(k, out _));
        static bool Is(JsonElement o, string k, string v) => o.GetProperty(k).ValueKind == JsonValueKind.String && o.GetProperty(k).GetString() == v;
        why = null;
        if (Keys(e, "node", "at", "ability") && Is(e, "at", At) && e.GetProperty("ability") is var ab && Keys(ab, "effects")
            && ab.GetProperty("effects") is { ValueKind: JsonValueKind.Array } fx && fx.GetArrayLength() == 1 && fx[0] is var d && Keys(d, "node", "amount", "target") && Is(d, "node", "damage")
            && d.GetProperty("target") is var t && Keys(t, "of", "mode", "controller") && Is(t, "of", "player") && Is(t, "mode", "each") && Is(t, "controller", "opponent")
            && d.GetProperty("amount") is var a && Keys(a, "kind", "times") && Is(a, "kind", "stillExiled")
            && a.GetProperty("times") is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out int times) && times >= 1)
            return new AbilityEffect(CardEffect.DelayedDamage, times, 0, "", "eachOpponent", null, "you", DelayUntil: TurnStep.End);
        why = "delayed ability not implemented in this shape (at your next end step, N damage to each opponent for each card still exiled)";
        return null;
    }
    /// <summary>A `delayed` that has no exileTop before it in its list.</summary>
    internal static bool Unlinked(JsonElement effects)
    {
        bool took = false;
        foreach (var e in effects.EnumerateArray())
        {
            string? n = e.ValueKind == JsonValueKind.Object && e.TryGetProperty("node", out var nn) && nn.ValueKind == JsonValueKind.String ? nn.GetString() : null;
            if (n == Node) took = true; else if (n == DelayedNode && !took) return true;
        }
        return false;
    }
}

/// <summary>After an exileTop's moves (400.7j): find the cards it took and let the player play them, then the rest of the list.</summary>
internal sealed record ExileTopTail(AbilityRun Run, string? Play, ImmutableArray<int> Taken, ReplacementTail Next) : ReplacementTail;

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (PlayFromExileTests): no expiry at each of the three moments; a land from exile uses no land play; the later damage counts every
    /// card in exile, not its own objects.</summary>
    [Flags] internal enum PlayFromExileAblation { None = 0, NoTurnEnd = 1, NoNextTurnEnd = 2, NoNextEndStep = 4, FreeLand = 8, CountByName = 16 }
    internal static PlayFromExileAblation TestPlayFromExileAblation { get; set; }
    private static bool Pfe(PlayFromExileAblation a) => (TestPlayFromExileAblation & a) != 0;

    /// <summary>What <paramref name="player"/> may do with a card outside their hand because an effect lets them (601.3, 116.2a, 716.3d): the one answer behind the
    /// offer, the cast and the land play. An exiled card with `Play` may be played as anything it could be from a hand (701.18b); the older two uses are casts only.</summary>
    private (bool Land, bool Spell, bool Adventure) PlayableOutsideHand(int player, int cardId)
    {
        if (Cards.AnyPrepare && State.Objects.TryGetValue(cardId, out var waiting) && Prepared.Waits(waiting)) return (false, MayCastPrepared(player, cardId), false); // D119 (723.3b)
        if (Cards.AnyCastFromTop && CastableFromTop(player, cardId) is var top && (top.Spell || top.Adventure)) return (false, top.Spell, top.Adventure); // D110: read afresh each time, nothing is granted
        if (State.PlayPermissions is not { } all || !State.Objects.TryGetValue(cardId, out var o)) return default;
        var p = all.FirstOrDefault(x => x.ObjectId == cardId && x.Player == player && (x.FromGraveyard ? o.Zone == Zone.Graveyard : o.Zone == Zone.Exile && State.Exile.Contains(cardId)));
        return p == null ? default : (p.Play, true, p.Play);
    }

    /// <summary>The offers for exiled cards this player may play, in the order the permissions were given, then for the top card of their library.</summary>
    private void AddExilePlayOffers(int pi, bool landNow, ImmutableArray<AvailableAction>.Builder avail)
    {
        void Offer(int id)
        {
            var may = PlayableOutsideHand(pi, id);
            if (!may.Spell && !may.Adventure || !State.Objects.TryGetValue(id, out var xo) || !Cards.TryGet(xo.DefinitionId, out var def) || def == null) return;
            if (def.IsLand) { if (may.Land && landNow) avail.Add(new AvailableAction(PriorityActionType.PlayLand, id, def.Id)); return; }
            if (may.Adventure && def.AdventureId is string advId && Cards.TryGet(advId, out var adv) && adv != null && CastableNow(pi, adv, id))
                avail.Add(new AvailableAction(PriorityActionType.CastAdventure, id, adv.Id) { TargetsRequired = AdventureTargetsOffered(adv, def) });
            if (may.Spell && CastableNow(pi, def, id) && SpellDiscardPayable(pi, def, id))
                avail.Add(new AvailableAction(PriorityActionType.CastSpell, id, def.Id) { TargetsRequired = def.TargetsRequired });
        }
        foreach (var perm in State.PlayPermissions ?? ImmutableList<PlayPermission>.Empty) if (perm.Player == pi && !perm.FromGraveyard) Offer(perm.ObjectId);
        if (Cards.AnyCastFromTop && TopSeenBy(pi) is int top) Offer(top); // D110 (601.3)
        if (Cards.AnyPrepare) foreach (int id in State.Exile) if (State.Objects.TryGetValue(id, out var copy) && Prepared.Waits(copy)) Offer(id); // D119 (723.3b)
    }

    // ------------------------------------------------------------------ exileTop
    /// <summary>"Exile the top N cards of your library [and you may play them]" (608.2h: N is read already; 609.3: as many as there are). One event group, as a
    /// blink's exile; a 616.1 choice may pause it.</summary>
    private bool RunExileTop(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        if (!AliveCheck(run.Controller)) return RunTail(next, null);
        var taken = State.Players[run.Controller].Library.Take(Math.Max(0, e.Value)).ToImmutableArray();
        int? cause = run.StackId < 0 ? null : run.StackId;
        var tail = new ExileTopTail(run, e.Word == "" ? null : e.Word, taken, next);
        if (taken.IsEmpty) return RunExileTopTail(tail);
        var moves = taken.Select(id => new MoveIntent(id, Zone.Exile, cause, "exiled from the top of the library", null, false, false, null)).ToImmutableArray();
        bool group = moves.Length > 1 && _group == null;
        if (group) OpenGroup(ExileGroupKind, State, taken.ToImmutableHashSet());
        ContinueMoves(moves, group ? new CloseGroupTail(ExileGroupKind, tail) : tail);
        return !Paused();
    }

    private bool RunExileTopTail(ExileTopTail t)
    {
        var exiled = ExiledFrom(t.Taken);
        if (t.Play is { } play && AliveCheck(t.Run.Controller))
            foreach (int id in exiled)
                Append(play == PlayFromExile.ThisTurn
                    ? new PlayPermissionGrantedEvent(0, id, t.Run.Controller, "701.18b", UntilEndOfTurn: true, Play: true)
                    : new PlayPermissionGrantedEvent(0, id, t.Run.Controller, "701.18b", Play: true, Until: play, GrantedTurn: play == PlayFromExile.NextTurnEnd ? State.TurnNumber : 0));
        return RunTail(HandOn(t.Next, r => r with { Exiled = exiled }), null);
    }

    /// <summary>The next effects of the same list, with what this one leaves for them.</summary>
    private static ReplacementTail HandOn(ReplacementTail next, Func<AbilityRun, AbilityRun> with)
        => next is AbilityEffectsTail a ? a with { Run = with(a.Run) } : next;

    /// <summary>400.7: the exiled objects these cards became by their latest logged move, those still in exile and cards.</summary>
    private ImmutableArray<int> ExiledFrom(ImmutableArray<int> oldIds)
    {
        var b = ImmutableArray.CreateBuilder<int>();
        foreach (int old in oldIds)
            for (int k = _log.Count - 1; k >= SandboxLogFloor; k--) // D67: a sandbox reads its own suffix only
                if (_log[k] is ObjectMovedZoneEvent mv && mv.OldObjectId == old) { if (StillExiledCard(mv.NewObject.Id)) b.Add(mv.NewObject.Id); break; }
        return b.ToImmutable();
    }

    // ------------------------------------------------------------------ "until ..." ends
    /// <summary>514.2: at cleanup, "this turn" ends, and "until the end of your next turn" on a turn of that player's after the one it was given in. Which turn that is
    /// is never worked out ahead: extra turns and players leaving change it.</summary>
    private void EndPermissionsAtCleanup()
    {
        foreach (var p in (State.PlayPermissions ?? ImmutableList<PlayPermission>.Empty).ToArray())
            if (p.UntilEndOfTurn && (TestGraveyardCastAblation & GraveyardCastAblation.NoTurnEnd) == 0 && !(p.Play && Pfe(PlayFromExileAblation.NoTurnEnd)))
                Append(new PlayPermissionEndedEvent(0, p.ObjectId, p.Player, "514.2: \"this turn\" ends")); // 0.3.42 (§6)
            else if (p.Until == PlayFromExile.NextTurnEnd && p.Player == State.ActivePlayer && State.TurnNumber > p.GrantedTurn && !Pfe(PlayFromExileAblation.NoNextTurnEnd))
                Append(new PlayPermissionEndedEvent(0, p.ObjectId, p.Player, "514.2: \"until the end of your next turn\" ends", p.Until));
    }

    /// <summary>500.4: "until your next end step" ends as that step begins, before anything triggers then, so nothing can be played in response.</summary>
    private void EndPermissionsAtEndStep()
    {
        if (State.Step != TurnStep.End || Pfe(PlayFromExileAblation.NoNextEndStep)) return;
        foreach (var p in (State.PlayPermissions ?? ImmutableList<PlayPermission>.Empty).Where(p => p.Until == PlayFromExile.NextEndStep && p.Player == State.ActivePlayer).ToArray())
            Append(new PlayPermissionEndedEvent(0, p.ObjectId, p.Player, "500.4: \"until your next end step\" ends", p.Until));
    }

    // ------------------------------------------------------------------ "at the beginning of your next end step"
    /// <summary>603.7a-c: the delayed ability, made now even for no cards; its cards travel in a link of their own (source -1: they never return).</summary>
    private bool RunDelayedDamage(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        if (!AliveCheck(run.Controller)) return RunTail(next, null);
        var link = (ExileLinkCreatedEvent)Append(new ExileLinkCreatedEvent(0, -1, run.Controller, run.Exiled ?? ImmutableArray<int>.Empty, "owner", "603.7"));
        var step = e.DelayUntil ?? TurnStep.End;
        int now = TurnStructure.AllSteps.IndexOf(State.Step), then = TurnStructure.AllSteps.IndexOf(step);
        var lki = SourceNowOrLast(run.SourceId, run.DefId, run.Controller);
        Append(new DelayedTriggerCreatedEvent(0, new DelayedTrigger(State.NextTriggerId, run.Controller, run.DefId, run.SourceId, $"{Cards.Get(run.DefId).Name}: damage for the cards still exiled",
            CardEffect.DelayedDamage, link.Seq, State.TurnNumber + (now >= 0 && now >= then ? 1 : 0), step, lki, Amount: new ComputedAmount("stillExiled", Times: e.Value), YourStep: true)));
        return RunTail(next, null);
    }

    /// <summary>The source as it is, or as it last existed (608.2h, 113.7a), read from its logged move: never what it was when the delayed ability was made.</summary>
    private LastKnownInfo SourceNowOrLast(int sourceId, string defId, int controller)
        => State.Objects.TryGetValue(sourceId, out var o) && o.Zone == Zone.Battlefield ? EffectHooks.LastKnownOf(o, State, Cards) : LastKnownFromLog(sourceId) ?? FallbackLKI(defId, controller);

    /// <summary>One damage event to each opponent, N for each card of the link that is still that object in exile (400.7); none: no damage (120.8).</summary>
    private void ResolveDelayedDamage(StackItem top)
    {
        var tail = new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects);
        var link = State.ExileLinks?.FirstOrDefault(l => l.LinkId == top.EffectValue);
        if (link == null) { RunTail(tail, null); return; }
        Append(new ExileLinkEndedEvent(0, link.LinkId, "603.7"));
        int cards = Pfe(PlayFromExileAblation.CountByName) ? State.Exile.Length : link.ExiledIds.Count(StillExiledCard);
        int n = Numbers.Times(cards, top.Amount?.Times ?? 1);
        if (n <= 0) { RunTail(tail, null); return; }
        bool here = State.Objects.TryGetValue(top.SourceObjectId, out var so) && so.Zone == Zone.Battlefield;
        var run = new AbilityRun(top.StackId, top.ControllerIndex, top.SourceObjectId, top.DefinitionId, 0, null,
            here ? null : SourceNowOrLast(top.SourceObjectId, top.DefinitionId, top.ControllerIndex),
            new[] { new AbilityEffect(CardEffect.DamageAny, n, 0, "", "eachOpponent", null, "eachOpponent") });
        RunAbilityEffects(run, 0, tail);
    }
}
