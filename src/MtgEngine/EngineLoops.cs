using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json.Serialization;

namespace MtgEngine;

// D126 (733.2; ruling ENGINE-2026-12-31-repeat-a-loop): a player does something once by hand and says "again, N times". The other players accept in turn order or name an earlier place where they
// will act; then the same choices are made again through the ordinary paths, round after round, never by arithmetic, so triggers, state-based actions and replacement effects happen as always. A run
// ends at the first thing that differs. This file: what a round is (read back from the log), the proposal and its answers, and the run; EngineLoopAnswers.cs makes one recorded choice again.

/// <summary>1.39.0 (D126; 733.2b): a place in one round where a player gets priority: its number (places of all players count up through the round) and what is on the stack then.</summary>
public sealed record LoopPlace(int Place, string Text);
/// <summary>1.39.0 (D126): where a loop is stopped: in this round (from 1), at this place, by this player.</summary>
public sealed record LoopStop(int Round, int Place, int Player);
/// <summary>1.39.0 (D126): how one round changes a player's permanents of one name: their number, the counters on them, and their power and toughness in all.</summary>
public sealed record LoopPermanentChange(string Name, int Number, int Counters, int Power, int Toughness);
/// <summary>1.39.0 (D126): what one round changes for a player. CardsDrawn is a number only: nobody knows the cards. Mana: what is left over in the pool.</summary>
public sealed record LoopSeatChange(int Seat, int Life, int CardsDrawn, int Poison, int Mana, ImmutableArray<LoopPermanentChange> Permanents);
/// <summary>1.39.0 (D126; 733.2a): something this player has just done that leads back to the same place. Loop: its number, for ProposeLoop. Steps: what happens in one round, as sentences. PerRound:
/// what one round changes, for each player it changes something for. Steady: the next three rounds change the same by the same amounts. WhyNot: why it can't be repeated; null: it can.
/// 1.40.0: Most: it can be repeated only this often (1 or 2), and MostWhy says why; null: as often as <see cref="GameEngine.MaxLoopTimes"/>.</summary>
public sealed record LoopOption(int Loop, ImmutableArray<string> Steps, ImmutableArray<LoopSeatChange> PerRound, bool Steady,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WhyNot = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Most = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? MostWhy = null);
/// <summary>1.39.0 (D126): the answer to PreviewLoop: those that can be repeated first. WhyNone: why there is nothing at all.</summary>
public sealed record LoopsPreview(ImmutableArray<LoopOption> Loops, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WhyNone = null);

/// <summary>1.39.0 (D126; 733.2b): Proposer wants to repeat Steps Times times. Asked of each other player in turn order. Places: where in a round this player gets priority. End: where a player asked
/// before stopped it, null while nobody has. The answer accepts (Stop left out) or names an earlier round and place; then the loop runs to there and this player must do something.</summary>
public sealed record LoopAnswerRequest(int RequestId, int PlayerIndex, int Proposer, int Times, ImmutableArray<string> Steps, ImmutableArray<LoopSeatChange> PerRound, ImmutableArray<LoopPlace> Places,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LoopStop? End = null) : DecisionRequest(RequestId, PlayerIndex, "LoopAnswer");
/// <summary>1.39.0 (D126): Round and Place null: accept (always legal, what a bot answers). Both set: stop there.</summary>
public sealed record LoopAnswerResponse(int RequestId, int PlayerIndex, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Round = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Place = null) : DecisionResponse(RequestId, PlayerIndex);

public sealed partial class GameEngine
{
    public const int MaxLoopTimes = 10000;
    private const int LoopTries = 3, LoopCandidates = 20, LoopMarksKept = 64;

    /// <summary>TEST-ONLY ablations (LoopTests): a place that differs is played on; the named place is passed by; the player who stopped may pass; what the engine suggests is taken for a payment;
    /// one just like it may be tapped where it was untapped; chance that starts in a later round goes unseen.</summary>
    [Flags] internal enum LoopAblation { None = 0, IgnoreDifference = 1, IgnorePlace = 2, MayPass = 4, NoRenaming = 8, LikeMayBeTapped = 16, IgnoreChance = 32 }
    internal static LoopAblation TestLoopAblation { get; set; }

    /// <summary>A player's priority that they used for something: where the log and the state stood at the question. Engine memory for finding a round; kept while the step lasts.</summary>
    private readonly record struct LoopMark(int At, GameState State, int Player);
    private List<LoopMark> _marks = new();
    private LoopRun? _loop;             // proposed and being answered, or running
    private bool _driving, _answering;  // the run is on; it is giving one of its own answers
    private (int Player, int At)? _mustAct; // 733.2c: who stopped a loop, and the log's length then

    /// <summary>One recorded choice: the question, its answer and the state it was asked in.</summary>
    private sealed record LoopStep(DecisionRequest Request, DecisionResponse Response, GameState At)
    {
        public bool Pass => Response is PriorityActionResponse { Action: PriorityActionType.Pass };
    }

    /// <summary>A stretch of the log that leads from one of a player's priorities back to the same place.</summary>
    private sealed class LoopRound
    {
        public required int From { get; init; }
        public required int Player { get; init; }
        public required GameState Start { get; init; }
        public List<LoopStep> Steps = new();
        public List<string> Lines = new(), Signs = new();
        public string? WhyNot;
    }

    private sealed class LoopRun
    {
        public required LoopRound Round { get; init; }
        public required int Times { get; init; }
        public required int Alive { get; init; }
        public Queue<int> ToAsk = new();
        public ImmutableArray<LoopSeatChange> PerRound = ImmutableArray<LoopSeatChange>.Empty;
        public LoopStop? End;
        public bool Running;
        public int Done, Index;             // rounds finished; the next step of this round
        public GameState? Base;             // this round's start: what it makes is counted from here
        public PriorityActionRequest? Passed; // a pass whose consequences aren't over: it is logged after them, as by hand
        public readonly Dictionary<int, int> Became = new(); public int Scanned; // 400.7: an object's next id
        public int Looked;                  // how far the log has been looked through for chance
        public List<(GameState State, int Log)>? Ends; // a preview keeps the state after each round
        public bool Narrow;                 // Pending lists the one ability to use again, not all there is
        public string? Why;
    }

    private void MarkPriority(PriorityActionRequest req, PriorityActionResponse resp, GameState at, int log)
    {
        if (IsSandbox || _imagined != null || resp.Action == PriorityActionType.ProposeLoop) return;
        if (_marks.Count > 0 && !SameStep(_marks[^1].State, State)) _marks.Clear();
        if (!SameStep(at, State) || resp.Action == PriorityActionType.Pass && !_marks.Exists(m => m.Player == req.PlayerIndex)) return; // only who has done something can repeat it
        if (_marks.Count == LoopMarksKept) _marks.RemoveAt(0);
        _marks.Add(new LoopMark(log, at, req.PlayerIndex));
    }

    private static bool SameStep(GameState a, GameState b) => a.TurnNumber == b.TurnNumber && a.Step == b.Step && a.CombatPhasesThisTurn == b.CombatPhasesThisTurn;
    /// <summary>The same place: the step, who has priority, and the same things on the stack from bottom to top. Ids, targets and numbers don't count.</summary>
    private static bool SamePlace(GameState a, GameState b)
    {
        if (!SameStep(a, b) || a.PriorityPlayer != b.PriorityPlayer || a.Stack.Length != b.Stack.Length) return false;
        for (int i = 0; i < a.Stack.Length; i++)
        {
            var (x, y) = (a.Stack[i], b.Stack[i]);
            if (x.Kind != y.Kind || x.DefinitionId != y.DefinitionId || x.ControllerIndex != y.ControllerIndex || x.AbilityIndex != y.AbilityIndex || x.TriggerName != y.TriggerName || x.Effect != y.Effect) return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ the round, read back from the log
    /// <summary>The round from this mark to now, or null where it isn't one: nothing was done in it, or it holds an earlier proposal. States are folded from the events (I4).</summary>
    private LoopRound? RoundSince(LoopMark mark)
    {
        var r = new LoopRound { From = mark.At, Player = mark.Player, Start = mark.State };
        GameState st = mark.State, asked = mark.State; var placed = new List<string>(); string? why = null;
        var lines = new List<List<string>>();
        for (int k = mark.At; k < _log.Count; k++)
        {
            if (_log[k] is LoopProposedEvent) return null;
            if (_log[k] is not DecisionLoggedEvent d)
            {
                why ??= WhyNotAgain(_log[k]);
                if (_log[k] is TriggerPlacedEvent t) placed.Add($"{DefName(t.DefinitionId)}'s triggered ability goes on the stack.");
                st = EventApplier.Apply(st, _log[k]);
                continue;
            }
            var step = new LoopStep(d.Request, d.Response, asked); asked = st;
            if (d.Response is CancelResponse) // 734.2: taken back, as if it was never begun
            {
                int begun = r.Steps.FindLastIndex(s => s.Request is PriorityActionRequest or FreeCastRequest);
                if (begun < 0) return null;
                r.Steps.RemoveRange(begun, r.Steps.Count - begun); lines.RemoveRange(begun, lines.Count - begun); placed.Clear();
                continue;
            }
            if (!step.Pass && d.Request.PlayerIndex != mark.Player) why ??= $"{State.Players[d.Request.PlayerIndex].Name} makes a choice in it.";
            if (!LoopAnswers.TryGetValue(d.Request.GetType(), out bool can) || !can) why ??= d.Request is SearchLibraryRequest or ScryRequest or LibraryLookRequest or ArrangeLibraryTopRequest or AssignFoundCardsRequest
                ? "A player looks at cards of a library in it." : "It holds a choice that can't be made again the same way.";
            r.Steps.Add(step); r.Signs.Add(SignOf(step));
            var line = new List<string>(); if (LineOf(step) is { } own) line.Add(own); line.AddRange(placed); placed.Clear();
            lines.Add(line);
        }
        if (!r.Steps.Exists(s => s.Request is PriorityActionRequest && !s.Pass && s.Request.PlayerIndex == mark.Player) || r.Steps[0].Request is not PriorityActionRequest) return null;
        r.Signs = r.Steps.ConvertAll(SignOf); r.Lines = lines.SelectMany(l => l).ToList(); r.WhyNot = why;
        return r;
    }

    /// <summary>What can't be foretold (733.2a): chance, and a look into a library. Drawing is allowed: how many cards, never which.</summary>
    private static string? WhyNotAgain(GameEvent e) => e switch
    {
        DiceRolledEvent => "A die is rolled in it.", CoinFlippedEvent => "A coin is flipped in it.",
        LibraryShuffledEvent => "A library is shuffled in it.", RandomChosenEvent => "Something is chosen at random in it.",
        LibraryScriedEvent or LibraryBottomedEvent or CardsRevealedEvent => "A player looks at cards of a library in it.",
        PlayerLeftEvent or PlayerLostEvent => "A player left the game in it.",
        _ => null,
    };

    private static string SignOf(LoopStep s) => s.Response is PriorityActionResponse a
        ? $"{s.Request.PlayerIndex} {a.Action} {(s.At.Objects.TryGetValue(a.CardObjectId, out var o) ? o.DefinitionId : "")} {a.AbilityIndex}" : $"{s.Request.PlayerIndex} {s.Request.Kind}";

    /// <summary>One choice as a sentence, or null where there is nothing to tell (a pass, a payment). Names only what everyone saw.</summary>
    private string? LineOf(LoopStep s)
    {
        string Name(int id) => s.At.Objects.TryGetValue(id, out var o) && o.Zone is Zone.Battlefield or Zone.Stack or Zone.Graveyard or Zone.Exile or Zone.Command && HiddenLink(s.At, id) == null ? NameIn(o!, s.At) : "a card";
        string Names(IEnumerable<int> ids) => string.Join(", ", ids.Select(Name));
        string Aim(ImmutableArray<Target> ts) => ts.IsEmpty ? "Choose no target." : "Choose " + string.Join(", ", ts.Select(t => t.Type == TargetType.Player ? State.Players[t.Id].Name : t.Type == TargetType.StackItem
            ? (s.At.Stack.FirstOrDefault(i => i.StackId == t.Id) is { } it ? StackName(it) : "a spell") : Name(t.Id))) + (ts.Length == 1 ? " as the target." : " as the targets.");
        switch (s.Request, s.Response)
        {
            case (PriorityActionRequest q, PriorityActionResponse a):
                if (a.Action == PriorityActionType.Pass) return null;
                string what = s.At.Objects.TryGetValue(a.CardObjectId, out var o) ? NameIn(o, s.At) : "a card";
                return a.Action switch
                {
                    PriorityActionType.PlayLand => $"Play {what}.", PriorityActionType.ActivateManaAbility => $"Tap {what} for mana.",
                    PriorityActionType.ActivateAbility => q.Available.FirstOrDefault(x => x.Type == a.Action && x.CardObjectId == a.CardObjectId && x.AbilityIndex == a.AbilityIndex)?.Sentence is { } own ? $"{what}: {own}" : $"Use an ability of {what}.",
                    _ => $"Cast {what}.",
                };
            case (AbilityTargetsRequest, AbilityTargetsResponse a): return Aim(a.Targets);
            case (TargetSelectionRequest, TargetSelectionResponse a): return Aim(a.Targets);
            case (ChooseCopyTargetsRequest, ChooseCopyTargetsResponse a): return a.Targets.IsEmpty ? "Keep the targets." : Aim(a.Targets);
            case (ChooseXRequest, ChooseXResponse a): return $"X is {a.X}.";
            case (OptionalEffectRequest, OptionalEffectResponse a): return a.Use ? "Say yes to what you may do." : "Say no to what you may do.";
            case (ManaChoiceRequest q, ManaChoiceResponse a): return $"Add {string.Concat((q.Combinations is { } sets ? sets[a.OptionIndex] : Enumerable.Repeat(q.Options[a.OptionIndex], Math.Clamp(q.Amount, 1, 10))).Select(Describe.ManaText))}.";
            case (ChooseModesRequest q, ChooseModesResponse a): return "Choose: " + string.Join("; ", a.Modes.Select(m => q.Options.FirstOrDefault(x => x.Index == m)?.Sentence ?? $"mode {m}"));
            case (ChooseWordRequest, ChooseWordResponse a): return $"Choose {a.Choice}.";
            case (AbilityCostChoiceRequest q, AbilityCostChoiceResponse a): return $"Pay with {Names(q.Options[a.OptionIndex])}.";
            case (ChooseObjectsRequest, ChooseObjectsResponse a): return a.Chosen.IsEmpty ? "Choose nothing." : $"Choose {Names(a.Chosen)}.";
            case (DiscardRequest q, DiscardResponse): return $"Discard {(q.CountToDiscard == 1 ? "a card" : q.CountToDiscard + " cards")}.";
            default: return null;
        }
    }
    private string NameIn(GameObject o, GameState s) => EffectHooks.TryEffectiveDef(o, s, Cards, out var d) && d != null ? d.Name : DefName(o.DefinitionId);
    private string StackName(StackItem it) => it.Kind switch { StackItemKind.Spell => DefName(it.DefinitionId), StackItemKind.ActivatedAbility => $"{DefName(it.DefinitionId)}'s ability", _ => $"{DefName(it.DefinitionId)}'s triggered ability" };

    private ImmutableArray<LoopPlace> PlacesOf(LoopRound r, int seat)
        => r.Steps.Select((s, i) => (s, i)).Where(x => x.s.Pass && x.s.Request.PlayerIndex == seat).Select(x => new LoopPlace(x.i, x.s.At.Stack.IsEmpty ? "The stack is empty."
            : $"{StackName(x.s.At.Stack[^1])} is on the stack{(x.s.At.Stack.Length > 1 ? $", with {x.s.At.Stack.Length - 1} more under it" : "")}.")).ToImmutableArray();

    // ------------------------------------------------------------------ the preview (733.2a: what can be proposed)
    /// <summary>Runner twin of <see cref="PlayerSeat.PreviewLoop"/>.</summary>
    public LoopsPreview PreviewLoopFor(int seat)
    {
        static LoopsPreview None(string why) => new(ImmutableArray<LoopOption>.Empty, why);
        if (PreviewNotAllowed(seat) is string not) return None(not);
        if (Pending is not PriorityActionRequest { MustAct: false } || Pending.PlayerIndex != seat) return None("Only a player with priority can propose to repeat something (733.2a).");
        var found = new List<(LoopRound Round, LoopOption Option)>(); int seen = 0;
        for (int i = _marks.Count - 1; i >= 0 && seen < LoopCandidates && found.Count(f => f.Option.WhyNot == null) < 3; i--)
        {
            if (_marks[i].Player != seat || !SamePlace(_marks[i].State, State)) continue;
            seen++;
            if (RoundSince(_marks[i]) is not { } r || found.Exists(f => f.Option.WhyNot == null && Repeats(r.Signs, f.Round.Signs))) continue; // twice the same round is the same loop
            found.Add((r, TryRound(r)));
        }
        return found.Count == 0 ? None("You have done nothing in this step that leads back to where you are now.") : new(found.OrderBy(f => f.Option.WhyNot == null ? 0 : 1).Select(f => f.Option).ToImmutableArray());
    }
    private static bool Repeats(List<string> all, List<string> one) => all.Count % one.Count == 0 && Enumerable.Range(0, all.Count).All(i => all[i] == one[i % one.Count]);

    /// <summary>Plays three more rounds on a sandbox as the proposer may know the game (I24): what one does, or why it can't go on.</summary>
    private LoopOption TryRound(LoopRound r)
    {
        LoopOption Option(ImmutableArray<LoopSeatChange> per, bool steady, string? why) => new(r.From, r.Lines.ToImmutableArray(), per, steady, why);
        if (r.WhyNot != null) return Option(ImmutableArray<LoopSeatChange>.Empty, false, r.WhyNot);
        var sb = new GameEngine(this, r.Player) { Pending = null };
        var run = new LoopRun { Round = r, Times = LoopTries, Alive = sb.State.AliveCount, Running = true, Scanned = r.From, Looked = sb._log.Count, Ends = new() { (sb.State, sb._log.Count) } };
        sb._loop = run; sb.DriveLoop();
        var per = Enumerable.Range(0, run.Ends.Count - 1).Select(i => sb.ChangeBetween(run.Ends[i], run.Ends[i + 1])).ToList();
        string? whyNot = run.Done == 0 ? $"It can't be done again: {run.Why}" : null;
        var option = Option(per.Count == 0 ? ImmutableArray<LoopSeatChange>.Empty : per[0], per.Count == LoopTries && per.TrueForAll(p => SameChange(p, per[0])), whyNot);
        return run.Done is 0 or LoopTries ? option : option with { Most = run.Done, MostWhy = $"It can be done only {(run.Done == 1 ? "once" : "twice")} more: {run.Why}" };
    }

    private ImmutableArray<LoopSeatChange> ChangeBetween((GameState State, int Log) a, (GameState State, int Log) b)
    {
        var drawn = new int[a.State.Players.Length];
        for (int k = a.Log; k < b.Log; k++) if (_log[k] is CardDrawnEvent d) drawn[d.PlayerIndex]++;
        var (was, now) = (Sums(a.State), Sums(b.State));
        var res = ImmutableArray.CreateBuilder<LoopSeatChange>();
        foreach (var p in b.State.Players)
        {
            var q = a.State.Players[p.Index];
            var perms = was.Keys.Union(now.Keys).Where(k => k.Seat == p.Index).OrderBy(k => k.Name, StringComparer.Ordinal).Select(k => (k.Name, A: was.GetValueOrDefault(k), B: now.GetValueOrDefault(k)))
                .Where(x => x.A != x.B).Select(x => new LoopPermanentChange(x.Name, x.B.N - x.A.N, Numbers.Hold(x.B.C - x.A.C), Numbers.Hold(x.B.P - x.A.P), Numbers.Hold(x.B.T - x.A.T))).ToImmutableArray();
            var c = new LoopSeatChange(p.Index, Numbers.Subtract(p.Life, q.Life), drawn[p.Index], p.PoisonCounters - q.PoisonCounters, Numbers.Subtract(p.Mana.Total, q.Mana.Total), perms);
            if (c.Life != 0 || c.CardsDrawn != 0 || c.Poison != 0 || c.Mana != 0 || !perms.IsEmpty) res.Add(c);
        }
        return res.ToImmutable();
        Dictionary<(int Seat, string Name), (int N, long C, long P, long T)> Sums(GameState s)
        {
            var sums = new Dictionary<(int, string), (int N, long C, long P, long T)>();
            foreach (var g in TokenGroups.Each(s))
            {
                var key = (EffectHooks.DerivedController(g.Rep, s, Cards), NameIn(g.Rep, s)); var t = sums.GetValueOrDefault(key);
                long counters = g.Rep.PlusOneCounters + (long)g.Rep.HoneCounters + (g.Rep.Counters?.Sum(x => (long)x.Count) ?? 0);
                bool creature = EffectHooks.DerivedTypes(g.Rep, s, Cards).types.Contains("Creature");
                sums[key] = (t.N + g.Count, t.C + counters * g.Count, t.P + (creature ? (long)EffectHooks.FullPower(g.Rep, s, Cards) * g.Count : 0), t.T + (creature ? (long)EffectHooks.FullToughness(g.Rep, s, Cards) * g.Count : 0));
            }
            return sums;
        }
    }
    private static bool SameChange(ImmutableArray<LoopSeatChange> a, ImmutableArray<LoopSeatChange> b)
        => a.Length == b.Length && a.Zip(b).All(x => x.First with { Permanents = x.Second.Permanents } == x.Second && x.First.Permanents.SequenceEqual(x.Second.Permanents));

    // ------------------------------------------------------------------ the proposal and its answers (733.2a-b)
    private SubmitResult SubmitProposeLoop(PriorityActionRequest req, PriorityActionResponse resp)
    {
        if (_imagined != null) return SubmitResult.Fail("An imagined game has no loops to propose: it can simply be played on.");
        if (resp.Times is < 1 or > MaxLoopTimes) return SubmitResult.Fail($"A loop is repeated 1 to {MaxLoopTimes} times.");
        if (req.MustAct) return SubmitResult.Fail(MustActRefusal);
        int at = _marks.FindIndex(m => m.At == resp.Loop && m.Player == req.PlayerIndex);
        if (at < 0 || !SamePlace(_marks[at].State, State) || RoundSince(_marks[at]) is not { } round) return SubmitResult.Fail("You have done nothing in this step under that number that leads back to where you are now (733.2a).");
        var option = TryRound(round);
        if (option.WhyNot is { } why) return SubmitResult.Fail(why);
        if (resp.Times > option.Most) return SubmitResult.Fail(option.MostWhy!);
        Append(new LoopProposedEvent(0, req.PlayerIndex, resp.Loop, resp.Times));
        _loop = new LoopRun { Round = round, Times = resp.Times, Alive = State.AliveCount, PerRound = option.PerRound, Scanned = round.From };
        for (int p = State.NextAliveAfter(req.PlayerIndex); p != req.PlayerIndex; p = State.NextAliveAfter(p)) _loop.ToAsk.Enqueue(p);
        AskLoopAnswer(_loop);
        return SubmitResult.Success();
    }

    private void AskLoopAnswer(LoopRun run)
    {
        Pending = null;
        if (run.ToAsk.TryDequeue(out int p)) Pending = new LoopAnswerRequest(NextReq(), p, run.Round.Player, run.Times, run.Round.Lines.ToImmutableArray(), run.PerRound, PlacesOf(run.Round, p), run.End);
        else { run.Running = true; run.Looked = _log.Count; } // SubmitDecision drives it, once this last answer is logged
    }

    private SubmitResult SubmitLoopAnswer(LoopAnswerRequest req, LoopAnswerResponse resp)
    {
        var run = _loop ?? throw new InvalidOperationException("a loop answer with no loop proposed");
        if (resp.Round != null || resp.Place != null)
        {
            if (resp.Round is not int r || resp.Place is not int at) return SubmitResult.Fail("Name both the round and the place, or neither to accept.");
            if (!req.Places.Any(x => x.Place == at)) return SubmitResult.Fail("You don't get priority at that place.");
            if (r < 1 || r > run.Times) return SubmitResult.Fail($"The loop has rounds 1 to {run.Times}.");
            if (run.End is { } e && (r, at).CompareTo((e.Round, e.Place)) >= 0) return SubmitResult.Fail("It was already stopped before that; name an earlier place, or accept (733.2b).");
            run.End = new LoopStop(r, at, req.PlayerIndex);
        }
        AskLoopAnswer(run);
        return SubmitResult.Success();
    }

    // ------------------------------------------------------------------ the run
    /// <summary>At a player's priority while a loop runs. True: the player passed there in the recorded round and passes again. False: the proposer acts here (their request is then answered from the
    /// record), or the loop has ended and the request is an ordinary one.</summary>
    private bool LoopPasses()
    {
        var run = _loop!; var round = run.Round;
        LogPass(run);
        if (State.AliveCount != run.Alive) return EndLoop(run, "A player left the game.");
        if (ChanceIn(run) is { } chance) return EndLoop(run, chance);
        if (run.Index == round.Steps.Count)
        {
            if (!Here(round.Start)) return EndLoop(run, Differs);
            run.Done++; run.Index = 0; run.Ends?.Add((State, _log.Count));
            if (run.Done == run.Times) return EndLoop(run, "It was done as often as proposed.");
        }
        var step = round.Steps[run.Index];
        if (step.Request is not PriorityActionRequest || !Here(step.At)) return EndLoop(run, Differs);
        if (run.Index == 0) run.Base = State;
        if (run.End is { } end && run.Done + 1 == end.Round && run.Index == end.Place && (TestLoopAblation & LoopAblation.IgnorePlace) == 0) return EndLoop(run, $"{State.Players[end.Player].Name} stopped it here.", end.Player);
        if (!step.Pass) return false;
        run.Passed = new PriorityActionRequest(NextReq(), State.PriorityPlayer, State.Step, false, JustPass); run.Index++;
        Append(new PriorityPassedEvent(0, State.PriorityPlayer));
        return true;
        bool Here(GameState then) => SamePlace(then, State) || (TestLoopAblation & LoopAblation.IgnoreDifference) != 0 && then.PriorityPlayer == State.PriorityPlayer;
    }
    /// <summary>733.2a: what can't be foretold and wasn't in the recorded round: the run goes no further than the round it happens in.</summary>
    private string? ChanceIn(LoopRun run)
    {
        string? why = null;
        for (; run.Looked < _log.Count; run.Looked++) why ??= WhyNotAgain(_log[run.Looked]);
        return (TestLoopAblation & LoopAblation.IgnoreChance) != 0 ? null : why;
    }
    private const string Differs = "Something happened that didn't happen in the first round.";
    private const string MustActRefusal = "You stopped the loop here, so you can't pass now: do something (733.2c).";
    private static readonly ImmutableArray<AvailableAction> JustPass = ImmutableArray.Create(new AvailableAction(PriorityActionType.Pass, 0, ""));

    private void LogPass(LoopRun run)
    {
        if (run.Passed is not { } q) return;
        run.Passed = null; Append(new DecisionLoggedEvent(0, q, new PriorityActionResponse(q.RequestId, q.PlayerIndex, PriorityActionType.Pass)) { ByLoop = true });
    }

    private bool EndLoop(LoopRun run, string why, int? stoppedBy = null)
    {
        LogPass(run); run.Why = why; run.Running = false; _loop = null;
        Append(new LoopEndedEvent(0, run.Round.Player, run.Done, why, stoppedBy));
        if (run.Narrow && Pending is PriorityActionRequest) EmitPriorityRequest(); // the proposer is asked as usual
        if (stoppedBy is int p && (TestLoopAblation & LoopAblation.MayPass) == 0) _mustAct = (p, _log.Count);
        return false;
    }

    /// <summary>733.2c: this player stopped a loop here and nothing has happened since. Only where something can be done and paid for: nobody is stuck.</summary>
    private bool MustActNow(int player, ImmutableArray<AvailableAction> offers)
    {
        if (_mustAct is not { } m) return false;
        for (int k = m.At; k < _log.Count; k++) if (_log[k] is not DecisionLoggedEvent) { _mustAct = null; return false; }
        return m.Player == player && offers.Any(a => a.Type != PriorityActionType.Pass && (a.Payable || a.Affordable));
    }

    /// <summary>Runs an accepted loop to its end: each request the recorded round had is answered as it was, through SubmitOne, until <see cref="EndLoop"/>. Never nested.</summary>
    private void DriveLoop()
    {
        if (_driving) return;
        _driving = true;
        try
        {
            while (_loop is { Running: true } run)
            {
                if (Pending == null) { AutoAdvance(); if (!ReferenceEquals(_loop, run)) break; } // passes, and then a request or the end
                if (Pending == null || State.IsGameOver) { EndLoop(run, "The game ended."); break; }
                LogPass(run);
                if (ChanceIn(run) is { } chance) { EndLoop(run, chance); break; }
                if (run.Index == run.Round.Steps.Count) { EndLoop(run, Differs); break; }
                var (resp, why) = AnswerAgain(run, run.Round.Steps[run.Index], Pending);
                if (resp == null) { EndLoop(run, why!); break; }
                run.Index++;
                _answering = true; var did = SubmitOne(resp); _answering = false;
                if (did.Ok) run.Narrow = false; else { EndLoop(run, did.Rejection!.Reason); break; }
            }
        }
        finally { _driving = _answering = false; }
    }
}
