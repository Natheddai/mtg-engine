using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>PlayerApi 1.44.0 (D131, I24): what resolving the top of the stack does, if nobody responds. Legal=false carries the reason (I15). Run: how many items from the top down are the same.
/// Resolved: how many were resolved to get these numbers, so how far they go. Complete: everything asked for (the smaller of the count and Run) was resolved and each number is certain;
/// otherwise Reasons says in plain sentences why not. Waiting: the triggered abilities this causes, which are not resolved and in no number.</summary>
public sealed record StackPreview(bool Legal, string? Rejection, int Run, int Resolved, bool Complete, ImmutableArray<string> Reasons,
    ImmutableArray<StackPlayerOutcome> Players, ImmutableArray<PermanentCount> Gained, ImmutableArray<PermanentCount> Lost,
    ImmutableArray<CounterOutcome> Counters, ImmutableArray<WaitingAbility> Waiting);
/// <summary>LoseReason: null, or why this player loses (704.5): a state-based action right after the last resolved item, or the item itself.</summary>
public sealed record StackPlayerOutcome(int Seat, int LifeBefore, int LifeAfter, int PoisonBefore, int PoisonAfter,
    int HandBefore, int HandAfter, int LibraryBefore, int LibraryAfter, string? LoseReason);
/// <summary>So many permanents of this name that <paramref name="Controller"/> gains or loses. One that changes its controller is lost by the one and gained by the other.</summary>
public sealed record PermanentCount(string DefinitionId, string Name, int Controller, bool IsToken, int Count);
/// <summary>So many permanents whose counters of this kind ("+1/+1" or the counter's name) change alike, each from Before to After. Ids: those of them that are on the battlefield now.</summary>
public sealed record CounterOutcome(string DefinitionId, string Name, int Controller, string Kind, int Before, int After, int Count, ImmutableArray<int> Ids);
/// <summary>A triggered ability that will wait to be put on the stack, and how many times.</summary>
public sealed record WaitingAbility(string DefinitionId, string SourceName, int Controller, string Text, int Count);

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (StackPreviewTests). Never set by engine code.</summary>
    [Flags] internal enum StackPreviewAblation { None = 0, AnyAbility = 1, AnyItem = 2, ResolveTriggers = 4 }
    internal static StackPreviewAblation TestStackPreviewAblation { get; set; }
    private static bool StackOff(StackPreviewAblation a) => (TestStackPreviewAblation & a) != 0;

    /// <summary>Runner twin of <see cref="PlayerSeat.PreviewStack"/>.</summary>
    public StackPreview PreviewStackFor(int seat, int count)
    {
        static StackPreview No(string why) => new(false, why, 0, 0, false, ImmutableArray<string>.Empty, ImmutableArray<StackPlayerOutcome>.Empty, ImmutableArray<PermanentCount>.Empty,
            ImmutableArray<PermanentCount>.Empty, ImmutableArray<CounterOutcome>.Empty, ImmutableArray<WaitingAbility>.Empty);
        if (PreviewNotAllowed(seat) is string why) return No(why);
        if (Pending is not PriorityActionRequest) return No("The stack can be previewed only while a player has priority.");
        if (State.Stack.IsEmpty) return No("The stack is empty.");
        if (count < 1) return No("The number to resolve must be at least 1.");
        var sb = SandboxFor(seat);
        try { return sb.RunStack(count); }
        finally { EndRun(sb); }
    }

    // ------------------------------------------------------------------ which items are the same
    /// <summary>How many items from the top down are the same: the same ability (which one of its card, read from the trigger's log entry) under the same controller, and the whole item alike but for
    /// its number on the stack. All that a resolution reads of a trigger stands in its item (StackItem: amounts, objects and targets are stated when it is queued or placed), so alike items do the same
    /// thing; what set them off, which stands only in the log, may differ. The source may differ only for an effect that never reads it (<see cref="NoSourceRead"/>). A spell is alike to none.</summary>
    private int SameOnTop()
    {
        var stack = State.Stack; var top = stack[^1];
        if (top.Kind == StackItemKind.Spell) return 1;
        int n = 1; while (n < stack.Length && stack[^(n + 1)] is var i && i.Kind == top.Kind && i.ControllerIndex == top.ControllerIndex && i.DefinitionId == top.DefinitionId && i.Effect == top.Effect) n++;
        if (n == 1) return 1;
        var behind = QueuedBehind(stack.Skip(stack.Length - n)); string want = ItemText(top); var from = behind.GetValueOrDefault(top.StackId);
        for (int k = 1; k < n; k++)
        {
            var it = stack[^(k + 1)]; var q = behind.GetValueOrDefault(it.StackId);
            bool ability = top.Kind != StackItemKind.TriggeredAbility || from != null && q != null && q.Ability == from.Ability && (q.Ability != null || q.TriggerName == from.TriggerName) || StackOff(StackPreviewAblation.AnyAbility);
            if (!ability || ItemText(it) != want && !StackOff(StackPreviewAblation.AnyItem)) return k;
        }
        return n;
    }
    /// <summary>The item as text, without what makes no difference as it resolves: its number, its internal name and, where the effect never reads it, its source.</summary>
    private static string ItemText(StackItem i)
    {
        i = i with { StackId = 0, TriggerName = null };
        return JsonSerializer.Serialize(NoSourceRead(i) ? i with { SourceObjectId = 0, SourceLki = null } : i);
    }
    /// <summary>A triggered ability with a fixed number whose resolution (ResolveTop) reads its controller alone, not its source. In doubt an effect isn't named here.</summary>
    private static bool NoSourceRead(StackItem i) => i is { Kind: StackItemKind.TriggeredAbility, Pump: null, Amount: null, TargetSpec: null, Condition: null, DelayedUntilStep: null, Chapter: 0 }
        && i.Effect is CardEffect.GainLife or CardEffect.LoseLife or CardEffect.CreateToken or CardEffect.DrawCards;

    // ------------------------------------------------------------------ the run (on the sandbox)
    /// <summary>In a stack preview a triggered ability that would now go on the stack waits instead: it is taken down and left out. One without a legal target is dropped as in the game (603.3d).</summary>
    private bool SandboxHoldsTrigger(QueuedTrigger q)
    {
        if (_preview?.Waiting is not { } waiting || StackOff(StackPreviewAblation.ResolveTriggers)) return false;
        if (q.TargetSpec != null)
        {
            bool Enough(string spec, int min, int? seat) { var o = TriggerTargetOptions(spec, q.Controller, q.SourceObjectId); return (seat is int of ? o.Count(x => TargetSeat(new Target(x.Type, x.Id)) == of) : o.Length) >= min; }
            if (TriggerTargetGroups(q) is { } groups ? !groups.All(g => Enough(g.Spec, g.Min, g.Seat)) : !Enough(q.TargetSpec, 1, null)) return false;
        }
        waiting.Add(q);
        Append(new TriggerDroppedEvent(0, q.TriggerId, "waits outside the preview"));
        return true;
    }

    private StackPreview RunStack(int count)
    {
        var start = State; int run = SameOnTop(), asked = Math.Min(count, run), done = 0; var certain = State;
        var waiting = _preview!.Waiting = new List<QueuedTrigger>(); var reasons = new List<string>(); var lost = new Dictionary<int, string>(); bool draws = false; int early = 0;
        string After() => done == 0 ? "" : $" {done} of {asked} can be told.";
        while (done < asked)
        {
            var item = start.Stack[^(done + 1)]; int from = _log.Count, held = waiting.Count;
            string? stop = State.Stack.IsEmpty || State.Stack[^1].StackId != item.StackId ? "Something else is then on top of the stack." : ReadsHidden(item) ? HiddenWhy : ResolveOne(item.StackId) ?? HiddenSince(from);
            if (stop != null) { waiting.RemoveRange(held, waiting.Count - held); reasons.Add(stop + After()); break; }
            done++; certain = State; if (held == 0 && waiting.Count > 0 && done < asked) early = done;
            draws |= _log.Skip(from).Any(e => e is CardDrawnEvent);
            foreach (var l in _log.Skip(from).OfType<PlayerLostEvent>()) lost[l.PlayerIndex] = l.Reason;
            if (!State.IsGameOver && lost.Count == 0) continue;
            if (done < asked) reasons.Add($"{(lost.Count == 0 ? "The game ends" : $"{string.Join(" and ", lost.Keys.Order().Select(i => State.Players[i].Name))} {(lost.Count > 1 ? "lose" : "loses")} the game")}.{After()}");
            break;
        }
        if (draws) reasons.Add("Cards are drawn, and which ones isn't known.");
        if (early > 0) reasons.Add($"Other abilities trigger when {(early == 1 ? "the first" : $"number {early}")} resolves. They go on the stack above the rest, and what they do isn't in these numbers.");
        return new StackPreview(true, null, run, done, reasons.Count == 0, reasons.ToImmutableArray(), PlayersBetween(start, certain, lost),
            Counted(certain, start), Counted(start, certain), CountersBetween(start, certain), WaitingAbilities(waiting));
    }

    private const string HiddenWhy = "It uses a hidden card or a random result.";
    /// <summary>Known before it resolves: an effect that looks at hidden cards or uses chance. Trying it out with the hidden cards blank could come to nothing where the game asks or finds something
    /// (Rishkar's Expertise with an opponent's hand). A draw doesn't count here: how many cards move is certain.</summary>
    private bool ReadsHidden(StackItem it)
    {
        if (!Cards.TryGet(it.DefinitionId, out var def) || def == null) return true;
        return it.Kind switch
        {
            StackItemKind.TriggeredAbility => Reads(it.Effect, it.Pump?.Word) || Any(it.Pump?.List),
            StackItemKind.ActivatedAbility => AbilityOfItem(it, def) is { } a && Any(a.Effects),
            _ => Spell(def),
        };
        static bool Reads(CardEffect e, string? word) => (e != CardEffect.DrawCards || word == "random") && DslVocabulary.ReadsHiddenOrRandom(e, word);
        static bool Any(IEnumerable<AbilityEffect>? list) => list != null && list.Any(e => Reads(e.Effect, e.Word) || Any(e.List));
        static bool Spell(CardDefinition d) => Reads(d.Effect, null) || Any(d.SpellEffects) || d.Replacements?.Any(r => r.RevealCard != null) == true // 614.12a: a card revealed from a hand as it enters
            || d.Modal?.Modes.Any(m => m.Spell is { } s && Spell(s) || m.Ability is { } a && Any(a.Effects)) == true;
    }
    private string? HiddenSince(int from)
    {
        for (int k = from; k < _log.Count; k++)
            if (_log[k] is RandomChosenEvent or DiceRolledEvent or CoinFlippedEvent or LibraryShuffledEvent or LibraryBottomedEvent or LibraryScriedEvent or CardRevealedEvent or CardsRevealedEvent
                || _log[k] is ObjectMovedZoneEvent mv && (mv.FromZone == Zone.Library || mv.FromZone == Zone.Hand && mv.NewObject.OwnerIndex != _preview!.Seat)) return HiddenWhy;
        return null;
    }

    /// <summary>Every player passes until this item has left the stack and a player has priority again: what it does and the state-based actions after it (704.3). Or why that can't be told: a player is asked something.</summary>
    private string? ResolveOne(int stackId)
    {
        int from = _log.Count, most = PreviewEventsFor(State);
        while (!State.IsGameOver)
        {
            if (_log.Count - from > most) return "It does too much to try out here.";
            DecisionResponse answer;
            switch (Pending)
            {
                case PriorityActionRequest p:
                    if (!OnStack(stackId)) return null;
                    answer = new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass); break;
                case TriggerOrderRequest t: answer = new TriggerOrderResponse(t.RequestId, t.PlayerIndex, t.TriggerIds); break; // they only wait: their order changes nothing here
                case { } q: return $"{State.Players[q.PlayerIndex].Name} has a choice to make: {WhichChoice(q)}.";
                default: return "The engine can't tell.";
            }
            if (!SubmitDecision(answer).Ok) return "The engine can't tell.";
        }
        return null;
    }
    private bool OnStack(int stackId) { for (int k = State.Stack.Length - 1; k >= 0; k--) if (State.Stack[k].StackId == stackId) return true; return false; }

    private static string WhichChoice(DecisionRequest q) => q switch
    {
        OptionalEffectRequest { Cost: not null } or ManaSourcesRequest or AbilityManaPaymentRequest => "whether to pay a cost", OptionalEffectRequest => "whether to do what it says you may do",
        ReplacementOrderRequest => "which effect changes an event first", CommanderZoneChoiceRequest => "whether a commander goes to the command zone", AbilityTargetsRequest or ChooseCopyTargetsRequest => "a target",
        DiscardRequest => "what to discard", EntryChoiceRequest => "how a permanent enters", SearchLibraryRequest => "what to take from a library", ChooseObjectsRequest => "which ones", ChooseWordRequest => "a colour or a word",
        ChooseModesRequest => "a mode", ChooseXRequest => "a number", ProliferateRequest => "what to proliferate", _ => "how it goes on",
    };

    // ------------------------------------------------------------------ before and after
    private static ImmutableArray<StackPlayerOutcome> PlayersBetween(GameState a, GameState b, Dictionary<int, string> lost) => a.Players.Select((p, i) => (p, n: b.Players[i])).Select(x =>
        new StackPlayerOutcome(x.p.Index, x.p.Life, x.n.Life, x.p.PoisonCounters, x.n.PoisonCounters, x.p.Hand.Length, x.n.Hand.Length, x.p.Library.Length, x.n.Library.Length, lost.GetValueOrDefault(x.p.Index))).ToImmutableArray();

    private (string Id, string Name, int By, bool Token) CardOf(GameObject o, GameState s)
        => EffectHooks.TryEffectiveDef(o, s, Cards, out var d) && d != null ? (d.Id, d.Name, EffectHooks.DerivedController(o, s, Cards), o.IsToken) : (o.DefinitionId, DefName(o.DefinitionId), EffectHooks.DerivedController(o, s, Cards), o.IsToken);

    /// <summary>The permanents of <paramref name="of"/> that <paramref name="not"/> doesn't have under the same controller, by card.</summary>
    private ImmutableArray<PermanentCount> Counted(GameState of, GameState not)
    {
        if (of.Battlefield.Equals(not.Battlefield) && of.ContinuousEffects.Equals(not.ContinuousEffects) && of.Objects == not.Objects) return ImmutableArray<PermanentCount>.Empty;
        var there = not.Battlefield.ToHashSet();
        return of.Battlefield.Select(id => of.Objects[id]).Where(o => !there.Contains(o.Id) || EffectHooks.DerivedController(o, of, Cards) != EffectHooks.DerivedController(not.Objects[o.Id], not, Cards))
            .Select(o => CardOf(o, of)).GroupBy(c => c).Select(g => new PermanentCount(g.Key.Id, g.Key.Name, g.Key.By, g.Key.Token, g.Count())).ToImmutableArray();
    }

    private ImmutableArray<CounterOutcome> CountersBetween(GameState a, GameState b)
    {
        var all = new List<(string Id, string Name, int By, string Kind, int Before, int After, int Object)>(); var there = a.Battlefield.ToHashSet();
        foreach (int id in b.Battlefield)
        {
            var now = b.Objects[id]; var was = there.Contains(id) ? a.Objects[id] : null; if (ReferenceEquals(now, was)) continue;
            var kinds = Kinds(now); if (was != null) foreach (var (k, _) in Kinds(was)) kinds.TryAdd(k, 0);
            var before = was == null ? new SortedDictionary<string, int>() : Kinds(was);
            foreach (var (kind, n) in kinds) if (before.GetValueOrDefault(kind) is var m && m != n) { var c = CardOf(now, b); all.Add((c.Id, c.Name, c.By, kind, m, n, was == null ? 0 : id)); }
        }
        return all.GroupBy(c => (c.Id, c.Name, c.By, c.Kind, c.Before, c.After)).Select(g => new CounterOutcome(g.Key.Id, g.Key.Name, g.Key.By, g.Key.Kind, g.Key.Before, g.Key.After, g.Count(),
            g.Where(c => c.Object != 0).Select(c => c.Object).ToImmutableArray())).ToImmutableArray();
        static SortedDictionary<string, int> Kinds(GameObject o)
        {
            var d = new SortedDictionary<string, int>(StringComparer.Ordinal); if (o.PlusOneCounters != 0) d["+1/+1"] = o.PlusOneCounters;
            foreach (var c in NamedCounters.Visible(o) ?? ImmutableArray<NamedCounter>.Empty) d[c.Name] = c.Count;
            return d;
        }
    }

    private ImmutableArray<WaitingAbility> WaitingAbilities(List<QueuedTrigger> waiting)
        => waiting.GroupBy(q => (q.Ability, q.DefinitionId, q.SourceObjectId, q.Controller, q.Effect, q.TriggerName)).Select(g => (g.Key.DefinitionId, g.Key.Controller, Item: TriggerItem(_preview!.Seat, g.First()), N: g.Count()))
            .GroupBy(x => (x.DefinitionId, x.Item.SourceName, x.Controller, x.Item.Text)).Select(g => new WaitingAbility(g.Key.DefinitionId, g.Key.SourceName, g.Key.Controller, g.Key.Text, g.Sum(x => x.N))).ToImmutableArray();
}
