// Casting a spell while something resolves (D100; 608.2g; walkthrough cast-while-resolving §2-§6): "you may cast a spell from your hand without paying its mana
// cost" as one effect of a list. The question, the way back to it, and the rest of the list after the cast. The cast itself uses the ordinary steps.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>The effect `castFree`: the DSL shape the loader and the checker share: `from` hand, `filter` (a spell; absent: any), `manaValue` (a number or a computed amount;
/// absent: no limit) with `compare`, always `optional`.</summary>
internal static class CastFree
{
    internal const string Since = DslVocabulary.Batch12Since, Node = "castFree", Position = "castFree";
    internal static readonly string[] From = { "hand" }; // exile, graveyard and library: not built
    internal static readonly string[] Compares = { "<=", "=" };

    /// <summary>Why this `castFree` is not one that is built, or null (what the fields themselves can't say).</summary>
    internal static string? Refused(JsonElement e)
        => !(e.TryGetProperty("optional", out var o) && o.ValueKind == JsonValueKind.True) ? "castFree without \"optional\" not implemented (\"you may cast\")"
            : e.TryGetProperty("manaValue", out _) != e.TryGetProperty("compare", out _) ? "castFree takes `manaValue` and `compare` together, or neither" : null;

    /// <param name="amount">The computed limit the reducer moved out of `manaValue`, if any.</param>
    internal static AbilityEffect? Of(JsonElement e, ComputedAmount? amount, out string? why)
    {
        if ((why = Refused(e)) != null) return null;
        int limit = amount != null ? 0 : e.TryGetProperty("manaValue", out var m) && m.TryGetInt32(out int n) ? n : int.MaxValue;
        return new AbilityEffect(CardEffect.CastFree, limit, 0, "", "you", null, e.TryGetProperty("compare", out var c) ? c.GetString()! : "<=",
            GroupSelector: e.TryGetProperty("filter", out var f) ? f.GetRawText() : null, Amount: amount);
    }
    /// <summary>One list casts at most one spell so ("you may cast up to two" and the like are not built).</summary>
    internal static bool Twice(JsonElement effects)
        => effects.EnumerateArray().Count(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("node", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == Node) > 1;
    internal static object Manifest => new Dictionary<string, object> { ["since"] = Since, ["node"] = Node, ["word"] = "you", ["needs"] = "optional", ["together"] = new[] { "compare", "manaValue" }, ["maxPerList"] = 1 };
    internal const string TwiceRefused = "more than one free cast in an effect list not implemented";
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (CastFreeTests): the caster gets priority after the cast; a cancel starts the list again; the card's own timing is checked; cost increases
    /// are skipped; the limit is read as 1; a cast that never reached the stack drops the rest of the list; the caster is not looked for again after a paused cost.</summary>
    [Flags] internal enum CastFreeAblation { None = 0, PriorityAfter = 1, ListRestarts = 2, TimingChecked = 4, IncreasesSkipped = 8, LimitOne = 16, RestLost = 32, NoSecondLook = 64, ProhibitionIgnored = 128 }
    internal static CastFreeAblation TestCastFreeAblation { get; set; }
    private static bool Cfa(CastFreeAblation a) => (TestCastFreeAblation & a) != 0;

    /// <summary>For the random games and ValidateState: the cast in progress belongs to a resolving effect.</summary>
    internal bool StagedCastIsFree => _cast?.For != null;

    // ------------------------------------------------------------------ what can be cast
    /// <summary>608.2g, 601.3: each way to cast one card of the player's hand by this effect: the card, and its Adventure (716.3a), each by its own characteristics. The checks of
    /// BeginCast without the timing (the effect says when) and at the free price: the additional costs and increases must be payable (118.9d). A commander here pays no tax (903.8).</summary>
    private ImmutableArray<FreeCastOption> FreeCastOptions(PendingEffectChoice ec)
    {
        int player = ec.Player; var e = ec.Effect;
        if (!State.Players[player].IsAlive) return ImmutableArray<FreeCastOption>.Empty;
        bool exiled = e.Effect == CardEffect.PlayExiled, barred = CastProhibited(player) != null && !Cfa(CastFreeAblation.ProhibitionIgnored); // D110: the cards this permanent exiled, a land too
        int limit = Cfa(CastFreeAblation.LimitOne) ? 1 : exiled ? int.MaxValue : e.Value;
        var filter = e.GroupSelector is { } f ? EffectHooks.ParseSelectorCached(f) : null;
        var res = ImmutableArray.CreateBuilder<FreeCastOption>();
        void Half(int card, CardDefinition def)
        {
            if (barred || !def.Supported || def.IsLand) return;
            int mv = (def.Cost ?? ManaCost.Zero).Total; // 202.3e, 107.3b: X is 0; the printed one: no increase, reduction or tax
            if (e.Word == "=" ? mv != limit : mv > limit) return;
            if (filter != null && !Selectors.Matches(filter, new Candidate(CandidateKind.Spell, -1, Costs.SpellView(def, player)), new SelectorContext(-1, player))) return;
            if (Cfa(CastFreeAblation.TimingChecked) && !CanCastNow(player, def)) return;
            if (!HasLegalTargets(def, player) || !SpellDiscardPayable(player, def, card)) return; // 601.2c, 601.2h
            var total = Costs.SpellTotal(State, Cards, player, def, ImmutableArray<Target>.Empty, null, card, Ways.Free);
            if (!Cfa(CastFreeAblation.IncreasesSkipped) && !CastAffordable(player, def, total, out _, out _) && !(def.MayTarget && Costs.TargetDependentReduction(State, Cards, player, def))) return;
            res.Add(new FreeCastOption(card, def.Id, mv));
        }
        foreach (int id in exiled ? HiddenBy(ec.Run.SourceId) : State.Players[player].Hand)
        {
            if (!State.Objects.TryGetValue(id, out var o) || !Cards.TryGet(o.DefinitionId, out var def) || def == null) continue;
            if (exiled && def.IsLand) { if (def.Supported && LandPlayableNow(player)) res.Add(new FreeCastOption(id, def.Id, 0) { Land = true }); continue; } // 305.2b, 305.3
            Half(id, def);
            if (def.AdventureId is { } advId && Cards.TryGet(advId, out var adv) && adv != null) Half(id, adv);
        }
        return res.ToImmutable();
    }

    // ------------------------------------------------------------------ the question
    // map: effect castFree
    /// <summary>608.2g: the effect is reached: its limit was read just now, once (608.2h).</summary>
    private bool RunCastFree(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        var ec = new PendingEffectChoice(run, e, next, run.Controller);
        if (!IsSandbox) return AskFreeCast(ec);
        _preview!.Flag("LeftOutHidden", $"a free cast by {Cards.Get(run.DefId).Name} was left out"); // I24: it reads the hand and asks
        return EndFreeCast(ec, false);
    }

    /// <summary>The question, from live state; also where a cast taken back returns to (734.1). Nothing to cast: no question, and the list goes on (608.2d).</summary>
    private bool AskFreeCast(PendingEffectChoice ec)
    {
        var options = FreeCastOptions(ec);
        if (options.IsEmpty) return EndFreeCast(ec, false);
        _effectChoice = ec;
        Pending = new FreeCastRequest(NextReq(), ec.Player, ec.Run.SourceId, options);
        return false;
    }

    /// <summary>The rest of the list after a declined, impossible or (after its commit) made cast; "if you do" reads which.</summary>
    private bool EndFreeCast(PendingEffectChoice ec, bool cast)
    {
        _effectChoice = null;
        Pending = null;
        return RunTail(AfterFreeCast(ec.Next, cast), null);
    }
    private static ReplacementTail AfterFreeCast(ReplacementTail next, bool cast) => next is PlayExiledTail p && !cast ? p.Next : HandOn(next, r => r with { LastOptionalDeclined = !cast });

    private SubmitResult SubmitFreeCast(FreeCastRequest req, FreeCastResponse resp)
    {
        if (_effectChoice is not { Effect.Effect: CardEffect.CastFree or CardEffect.PlayExiled } ec) return SubmitResult.Fail("No matching free cast in progress (stale request).");
        if (resp.OptionIndex is not int i) { EndFreeCast(ec, false); return AfterResolutionPay(); }
        if (i < 0 || i >= req.Options.Length || !FreeCastOptions(ec).Contains(req.Options[i])) return SubmitResult.Fail($"Option {i} is not offered.");
        var o = req.Options[i];
        _effectChoice = null;
        Pending = null;
        if (o.Land) // D110 (305.3): it is played as the ability resolves, uses the turn's land play and gives nobody priority
        {
            MoveZone(o.CardObjectId, Zone.Battlefield, null, "land play", ec.Player, false, tail: new PlayLandTail(ec.Player) { Then = ec.Next });
            return AfterResolutionPay();
        }
        _cast = new PendingCast(o.CardObjectId, o.DefinitionId, ImmutableArray<Target>.Empty, false) { Alternative = Ways.Free, WayAsked = true, For = ec }; // 118.9a: the one alternative cost
        return ContinueCastChoices(ec.Player, o.CardObjectId, Cards.Get(o.DefinitionId));
    }

    // ------------------------------------------------------------------ the ways back (734.1, 800.4a)
    /// <summary>A cancel at any question of the cast: back to the question, not to priority.</summary>
    private SubmitResult CancelFreeCast(PendingEffectChoice ec)
    {
        _cast = null;
        Pending = null;
        if (Cfa(CastFreeAblation.ListRestarts) && ec.Next is AbilityEffectsTail a) RunAbilityEffects(a.Run, 0, a.Final);
        else AskFreeCast(ec);
        return AfterResolutionPay();
    }

    /// <summary>Whether a cast whose costs are being paid can go on: its caster is in the game and its card exists. Looked at again after a cost that paused.</summary>
    private bool CasterAndCardThere(CastPayTail t) => State.Players[t.Player].IsAlive && State.Objects.ContainsKey(t.HandCardId);

    /// <summary>800.4a: a player left while a cast of this kind was being announced or its question was open, and the cast is gone: the leaver's list goes on without it
    /// (INT-11); anyone else is asked again from live state.</summary>
    private void FreeCastAfterLeave(PendingEffectChoice ec, int leaver)
    {
        _cast = null;
        if (ec.Player == leaver) EndFreeCast(ec, false); else AskFreeCast(ec);
    }
}
