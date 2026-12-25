// The ways to pay for a spell while it is cast (601.2b, 601.2f-h, 118.9; DECISIONS D101): printed, without its mana cost, by mana value (Kentaro), overload (702.96), flashback
// (702.34). One list of ways behind the offer, the start of the cast, the price and the question. Only one alternative cost is ever paid (118.9a).
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (CastWaysTests): an overloaded spell resolves as printed; a flashback spell leaves the stack as usual; the tapped creature may also make mana;
    /// a copy forgets the way.</summary>
    [Flags] internal enum CastWaysAblation { None = 0, OverloadIgnored = 1, NoFlashbackExile = 2, TapAndMana = 4, CopyForgets = 8 }
    internal static CastWaysAblation TestCastWaysAblation { get; set; }
    private static bool Cwa(CastWaysAblation a) => (TestCastWaysAblation & a) != 0;

    private sealed record CastWay(string Kind, int? PermittedBy = null);

    /// <summary>Every way this player may pay for this card from where it is, whether or not it can be paid now. In a graveyard: flashback, and the others only with a permission.</summary>
    private List<CastWay> WaysToCast(int player, int cardId, CardDefinition def)
    {
        var ways = new List<CastWay>();
        bool sneaks = def.SneakCost != null, normal = !sneaks || CanCastNow(player, def); // D114: the other ways keep their own timing
        bool inGraveyard = State.Objects.TryGetValue(cardId, out var o) && o.Zone == Zone.Graveyard; bool costs = !(def.Cost ?? ManaCost.Zero).IsZero;
        if (!inGraveyard || GraveyardCastAllowed(cardId, player))
        {
            if (normal)
            {
                if (costs && FreeSpell(player, def)) ways.Add(new(Ways.Free, cardId));
                ways.Add(new(Ways.Printed));
                if (costs && ManaValueWay(player, def) is int src) ways.Add(new(Ways.ManaValue, src));
            }
            if (sneaks && SneakNow(player, def)) ways.Add(new(Ways.Sneak)); // 702.190a: only then
            if (def.OverloadCost != null) ways.Add(new(Ways.Overload));
        }
        if (inGraveyard && FlashbackOf(cardId, player) != null) ways.Add(new(Ways.Flashback));
        return ways;
    }

    /// <summary>702.34a: the flashback of a card in this player's own graveyard, or null.</summary>
    private FlashbackDef? FlashbackOf(int cardId, int player)
        => State.Objects.TryGetValue(cardId, out var o) && o.Zone == Zone.Graveyard && o.OwnerIndex == player && State.Players[player].Graveyard.Contains(cardId) && Cards.TryGet(o.DefinitionId, out var d) ? d?.Flashback : null;

    /// <summary>"You may pay {X} rather than pay the mana cost for Samurai spells you cast, where X is that spell's mana value" (Kentaro; 118.9): the permanent that permits it.
    /// Null too where it would change nothing: a mana cost of generic mana only.</summary>
    private int? ManaValueWay(int player, CardDefinition def)
    {
        if (def.Cost is not { } cost || cost with { Generic = 0 } == ManaCost.Zero) return null;
        foreach (var id in State.Battlefield)
            if (State.Objects.TryGetValue(id, out var o) && Ctl(o, StoredCtl.Conditions) == player && EffectHooks.EffectiveRuleStatics(o, State, Cards).Any(rs => rs.Node == DslVocabulary.CastForManaValue && SpellMatches(rs.Spells!, def, player))) return id;
        return null;
    }

    /// <summary>The spell as this way makes it (702.96a): its targets and effects are read from here, never from the printed card.</summary>
    internal static CardDefinition AsCast(CardDefinition def, string? way) => way == Ways.Overload && !Cwa(CastWaysAblation.OverloadIgnored) ? def.Overloaded ?? def : def;

    /// <summary>Why this way can't be chosen now, or null: no legal target (601.2c), nothing to tap (118.3), or its total can't be paid (601.2h).</summary>
    private string? WhyNotWay(int player, int cardId, CardDefinition def, CastWay way, bool priced = true)
    {
        var view = AsCast(def, way.Kind);
        if (!HasLegalTargets(view, player)) return "no legal target (601.2c)";
        var taps = WayPermanents(player, def, way.Kind);
        if (taps is { IsEmpty: true }) return way.Kind == Ways.Sneak ? "no unblocked attacking creature to return (702.190a)" : "nothing to tap for it (118.3)";
        if (!priced || view.MayTarget && Costs.TargetDependentReduction(State, Cards, player, view)) return null;
        var total = WayTotal(player, cardId, def, way.Kind);
        bool can = taps is { } ts ? ts.Any(t => CastAffordable(player, view, total, out _, out _, NoManaFrom(way.Kind, t))) : CastAffordable(player, view, total, out _, out _);
        return can ? null : $"{total} can't be paid (601.2h)";
    }
    private ManaCost WayTotal(int player, int cardId, CardDefinition def, string way)
        => Costs.SpellTotal(State, Cards, player, def, ImmutableArray<Target>.Empty, CommanderKeyIfInCommandZone(cardId), cardId, way);

    /// <summary>Some way to cast this card has its targets and its non-mana cost (what the offer needs; the price is shown with it).</summary>
    private bool SomeWay(int player, int cardId, CardDefinition def) => WaysToCast(player, cardId, def).Any(w => WhyNotWay(player, cardId, def, w, priced: false) == null);

    /// <summary>For the tests' own bots: every way that has its targets and its non-mana cost, with its total.</summary>
    internal List<(string Kind, ManaCost Total)> TestWays(int player, int cardId, CardDefinition def)
        => WaysToCast(player, cardId, def).Where(w => WhyNotWay(player, cardId, def, w, priced: false) == null).Select(w => (w.Kind, WayTotal(player, cardId, def, w.Kind))).ToList();

    /// <summary>601.2b: which cost to pay, when there is more than one way. Null with one: that way is taken.</summary>
    private AlternativeCostRequest? SpellChoice(int player, int cardId, CardDefinition def)
    {
        var ways = WaysToCast(player, cardId, def);
        if (ways.Count < 2) { if (ways.Count == 1 && ways[0].Kind != Ways.Printed) _cast = _cast! with { Alternative = ways[0].Kind }; return null; }
        return new AlternativeCostRequest(NextReq(), player, cardId, -1, ways.Select(w =>
        {
            string? no = WhyNotWay(player, cardId, def, w);
            return new AlternativeCostOption(w.Kind, Costs.BaseOf(def, w.Kind), no == null, w.PermittedBy) { WhyNot = no, Tap = w.Kind == Ways.Flashback ? def.Flashback!.Tap : null };
        }).ToImmutableArray()) { Cancelable = true, SpellObjectId = cardId };
    }

    /// <summary>The offer's price: the first way the pool pays, else the first a plan pays, else the first that has its targets.</summary>
    private AvailableAction PricedByWay(AvailableAction a, int player, List<PlanSource> sources)
    {
        var def = Cards.Get(a.DefinitionId); var pool = State.Players[player].Mana;
        if (pool.HasTagged) pool = pool.Flatten(SpendLegal(player, def));
        AvailableAction? best = null;
        foreach (var w in WaysToCast(player, a.CardObjectId, def))
        {
            if (WhyNotWay(player, a.CardObjectId, def, w, priced: false) != null) continue;
            var total = WayTotal(player, a.CardObjectId, def, w.Kind); var src = WithConvoke(player, def, sources); int life = State.Players[player].Life;
            var one = w.Kind != Ways.Sneak && WayPermanents(player, def, w.Kind) != null
                ? TapCostOptions(player, def).Select(t => Priced(a, total, pool, src.Where(s => s.ObjectId != t).ToList(), life)).OrderByDescending(x => x.Payable).ThenByDescending(x => x.Affordable).First() : Priced(a, total, pool, src, life);
            if (AsCast(def, w.Kind).TargetsRequired != a.TargetsRequired) one = one with { TargetsRequired = AsCast(def, w.Kind).TargetsRequired };
            if (best == null || one.Payable && !best.Payable || one.Affordable && !best.Affordable) best = one;
        }
        return best ?? a with { Payable = false, Affordable = false };
    }

    // ------------------------------------------------------------------ flashback paid by tapping (702.34a, 118.3; not {T}: a creature that came this turn may be tapped, 302.6)
    /// <summary>The untapped permanents this player controls that the flashback cost accepts, as they are now (I21, I23).</summary>
    private ImmutableArray<int> TapCostOptions(int player, CardDefinition def)
    {
        var sel = EffectHooks.ParseSelectorCached(def.Flashback!.Tap!);
        return State.Battlefield.Where(id => State.Objects.TryGetValue(id, out var o) && !o.Tapped && Ctl(o, StoredCtl.Actions) == player && Selectors.Matches(sel, Amounts.PermanentCandidate(o, State, Cards), new SelectorContext(-1, player))).OrderBy(id => id).ToImmutableArray();
    }

    /// <summary>After the targets: which permanent is tapped for the flashback cost. Asked when there is more than one; one that leaves the total unpayable is not offered.</summary>
    private SubmitResult? AskTapCost(int player, int cardId, CardDefinition def, ImmutableArray<Target> targets)
    {
        if (_cast is not { TapForCost: null, Alternative: var way } || WayPermanents(player, def, way) is not { } options) return null;
        var total = TotalCastCost(def, targets, player, cardId);
        var can = options.Where(t => CastAffordable(player, def, total, out _, out _, NoManaFrom(way, t))).ToImmutableArray();
        if (can.IsEmpty) return SubmitResult.Fail($"{def.Name}: {total} can't be paid beside {(way == Ways.Sneak ? "returning an unblocked attacker for its sneak" : "tapping a permanent for its flashback")} cost (601.2h).");
        if (can.Length == 1) { _cast = _cast with { TapForCost = can[0] }; return null; }
        Pending = new AbilityCostChoiceRequest(NextReq(), player, cardId, 0, way == Ways.Sneak ? "return" : "tap", 1, can.Select(t => ImmutableArray.Create(t)).ToImmutableArray()) { Cancelable = true, SpellObjectId = cardId };
        return SubmitResult.Success();
    }
    /// <summary>The permanent this cast taps as a cost: it can't make mana for the same cast.</summary>
    private int? TapReserved => Cwa(CastWaysAblation.TapAndMana) ? null : NoManaFrom(_cast?.Alternative, _cast?.TapForCost);

    /// <summary>The word of "prevent all damage that sources of the color of your choice would deal this turn" (Prismatic Strands).</summary>
    internal const string PreventChosenColor = "chosenColor";
    /// <summary>609.7b, 615.7: one entry, never used up, for whoever would be dealt the damage; the colour chosen stands in the logged entry (I3), the source's colours are read then.</summary>
    private void CreateColorShield(AbilityRun run, AbilityEffect e)
    {
        if (run.ChosenColor is not { } colour) return; // the player who would choose left (INT-11)
        Append(new ReplacementCreatedEvent(0, new ReplacementEntry(State.NextReplacementId, run.SourceId, run.DefId, "damage", "each", null, null, "preventDamage", 0, false,
            null, null, "untilEndOfTurn", null, false, _seq, 0, run.Controller, "all", null, PreventAll: true, SourceColor: colour)));
    }

    // ------------------------------------------------------------------ "exiled this way" (Winds of Abandon)
    /// <summary>608.2f, 701.23i: "for each creature exiled this way, its controller searches for a basic land card; those players put them onto the battlefield tapped, then shuffle".
    /// The creatures: those that left (wherever they ended up, Wizards 2019-06-14), each by who last controlled it. The players look in turn order (101.4), then every land enters
    /// at once, then each of them shuffles, also one who found nothing (701.23b).</summary>
    private bool RunLandsForExiled(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        var per = (run.LeftBy ?? ImmutableArray<(int Id, int Controller)>.Empty).Where(x => !(State.Objects.TryGetValue(x.Id, out var o) && o.Zone == Zone.Battlefield)).GroupBy(x => x.Controller).ToDictionary(g => g.Key, g => g.Count());
        var order = Enumerable.Range(0, State.Players.Length).Select(i => (State.ActivePlayer + i) % State.Players.Length).Where(p => per.ContainsKey(p) && State.Players[p].IsAlive).Select(p => (p, per[p])).ToImmutableArray();
        return NextLandSearch(new LandSearches(run, e.Search!, order, ImmutableArray<(int, int)>.Empty, next));
    }

    /// <summary>One player after another says what they find; nothing moves until all have (701.23i).</summary>
    private bool NextLandSearch(LandSearches s)
    {
        for (int i = s.At; i < s.Order.Length; i++)
        {
            var (player, many) = s.Order[i];
            if (!State.Players[player].IsAlive) continue; // 800.4a
            var spec = s.Spec with { Max = many };
            var eligible = SearchEligible(spec, player);
            if (eligible.IsEmpty) continue; // nothing to find: no choice, but they shuffle
            int rid = NextReq(), cause = s.Run.StackId < 0 ? -1 : s.Run.StackId;
            var (min, max) = SearchBounds(spec, eligible.Length);
            _search = new PendingSearch(rid, player, player, spec, cause, s.Next, ImmutableArray<int>.Empty, "search") { Group = s with { At = i + 1 } };
            Pending = new SearchLibraryRequest(rid, player, cause, player, State.Players[player].Library, eligible, min, max, SearchPurpose(spec)) { Sentence = Describe.SearchRequestSentence(spec), CardDefinitions = DefinitionsOf(State.Players[player].Library) };
            return false;
        }
        var moves = s.Found.Where(f => State.Players[f.Player].IsAlive && State.Players[f.Player].Library.Contains(f.Card))
            .Select(f => new MoveIntent(f.Card, Zone.Battlefield, s.Run.StackId < 0 ? null : s.Run.StackId, "search", null, true, false, null)).ToImmutableArray();
        var tail = new ShuffleTail(s.Order.Select(o => o.Player).ToImmutableArray(), s.Next);
        if (moves.IsEmpty) return RunTail(tail, null);
        bool group = moves.Length > 1 && _group == null;
        if (group) OpenGroup("search", State);
        ContinueMoves(moves, new SearchFinishTail(group, -1, tail), moves.Length > 1 ? ImmutableArray<int>.Empty : null);
        return Pending == null;
    }
    private bool RunShuffleTail(ShuffleTail t)
    {
        foreach (int p in t.Players) if (State.Players[p].IsAlive) ShufflePlayer(p); // 701.24
        return RunTail(t.Next, null);
    }

    /// <summary>What a run's exile takes and who controls each now (608.2h), handed to the next effects of the list.</summary>
    private ReplacementTail HandOnLeavers(ReplacementTail next, IEnumerable<int> ids)
        => HandOn(next, r => r with { LeftBy = ids.Where(id => State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield).Select(id => (id, Ctl(State.Objects[id]))).ToImmutableArray() });

    /// <summary>"Exile each [group]": matched once, now (I21); one simultaneous event (603.10a). A creature whose own ability replaces moves goes last, as in RunDestroyGroup.</summary>
    private bool RunExileGroup(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        var sources = State.ReplacementEffects.Select(r => r.SourceObjectId).ToHashSet();
        var ids = GroupNow(run, e.GroupSelector!).OrderBy(id => sources.Contains(id) ? 1 : 0).ToImmutableArray();
        next = HandOnLeavers(next, ids);
        if (ids.IsEmpty) return RunTail(next, null);
        bool group = ids.Length > 1 && _group == null;
        if (group) OpenGroup(ExileGroupKind, State, ids.ToImmutableHashSet());
        ContinueMoves(ids.Select(id => new MoveIntent(id, Zone.Exile, run.StackId < 0 ? -1 : run.StackId, "exiled", null, false, false, null)).ToImmutableArray(), group ? new CloseGroupTail(ExileGroupKind, next) : next);
        return !Paused();
    }
}

/// <summary>The searches one instruction makes several players do (701.23i): who looks for how many, whose turn it is, and what was found so far.</summary>
internal sealed record LandSearches(AbilityRun Run, SearchSpec Spec, ImmutableArray<(int Player, int Many)> Order, ImmutableArray<(int Player, int Card)> Found, ReplacementTail Next, int At = 0);
/// <summary>701.24: these players shuffle, in this order, after the lands entered.</summary>
internal sealed record ShuffleTail(ImmutableArray<int> Players, ReplacementTail Next) : ReplacementTail;
