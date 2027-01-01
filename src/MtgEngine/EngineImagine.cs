using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace MtgEngine;

// 0.3.92 (PlayerApi 1.41.0, D128, I26; the copy: 0.3.93, D129; ruling ENGINE-2027-01-01-play-ahead and its walkthrough): a player program takes a copy of the game as its seat may know it, says what the hidden
// cards are, and plays on by the full rules. Nothing of the real game's hidden part goes into the copy: hidden cards are made anew from the guess (new ids too), the random stream is the
// guess's, the log begins as a public extract, and the definitions are what the seat may know and what the guess hands over. The real game is only read (I24).

/// <summary>What a player program supposes of the cards its seat can't see. Definitions: where the names in the lists are looked up. Seed: what chance brings in the imagined game.
/// Seats: one entry per seat it says something of; a seat left out has blank cards, which nobody can play.</summary>
public sealed record Guess(CardDatabase Definitions, ulong Seed, ImmutableArray<SeatGuess> Seats);
/// <summary>The definition ids of one seat's hand, its library (the top card first) and its own cards face down in exile, each list with one entry for every card of its zone (or left out:
/// all blank). A null or empty entry is a blank card. An entry for a card the asking seat sees already changes nothing.</summary>
public sealed record SeatGuess(int Seat, ImmutableArray<string?> Hand, ImmutableArray<string?> Library, ImmutableArray<string?> FaceDownExile = default);
/// <summary>The imagined game, or why there is none.</summary>
public sealed record ImagineResult(ImaginedGame? Game, string? Refused);

/// <summary>A game of its own, on guessed cards, by the full rules. The player program answers for every seat. It is no way to the real game, to an engine or to a log.</summary>
public sealed class ImaginedGame
{
    private readonly GameEngine _engine;
    internal ImaginedGame(GameEngine engine) => _engine = engine;
    /// <summary>The question that waits for an answer, whichever seat's it is; null once the game is over.</summary>
    public DecisionRequest? Pending => _engine.Pending;
    /// <summary>Answer it, for the seat it is addressed to. An illegal answer is refused with a reason and changes nothing (as in the real game).</summary>
    public SubmitResult Submit(DecisionResponse response) => _engine.SubmitDecision(response);
    /// <summary>What this seat would see here.</summary>
    public PlayerView View(int seat) => _engine.ViewFor(seat);
    /// <summary>The printed facts of any card of this imagined game, else null.</summary>
    public CardFactsView? CardFacts(string definitionId) => _engine.CardFactsFor(0, definitionId);
    public bool IsOver => _engine.State.IsGameOver;
    /// <summary>The seat that won; null while it goes on and after a draw.</summary>
    public int? Winner => _engine.State.Winner;
    /// <summary>A second game that stands where this one does, at any question, in the middle of a cast too. The two go on apart: the same answers bring the same in both (chance too), and nothing
    /// done in one shows in the other. 1.43.0 (D130): each may be played on a thread of its own, at the same time; one game is never used by two threads at once, but for this call: several threads may
    /// copy a game that nobody is playing.</summary>
    public ImaginedGame Copy() => new(_engine.CopyImagined());
}

public sealed partial class GameEngine
{
    /// <summary>The first id of a card made from a guess. The ids of a real library are its deck list's places, so an imagined search or scry would show its order.
    /// Beyond every real id, and small enough for the replacement ids made from an object's id (64 times it: <see cref="ReplacementEngine"/>).</summary>
    internal const int FirstImaginedId = 30_000_000;

    /// <summary>In an imagined game: who the commanders are, by key (903.3: public), for one that the guess puts nowhere. Null on every other engine.</summary>
    private ImaginedFacts? _imagined;
    private sealed record ImaginedFacts(ImmutableDictionary<int, (int Owner, string DefinitionId)> Commanders);

    /// <summary>TEST-ONLY ablations (each shown failing in ImagineTests): something hidden is taken from the real game. Never set by engine code.</summary>
    [Flags] internal enum ImagineAblation { None = 0, RealIds = 1, CommanderInPlace = 2, WholeLog = 4, RealDatabase = 8, RealRandom = 16 }
    internal static ImagineAblation TestImagineAblation { get; set; }
    private static bool Ima(ImagineAblation a) => (TestImagineAblation & a) != 0;

    /// <summary>Every instance field of GameEngine and what an imagined game begins with (a test lists the fields by reflection). guessed: made from what the seat may know and the guess;
    /// staging: null, as <see cref="OpenStaging"/> demands; asked anew: the question; copied; extract: <see cref="PublicLog"/>; fresh; scratch; own; test: as in SandboxFieldTable.</summary>
    internal static IReadOnlyDictionary<string, string> ImaginedFieldTable => SandboxFieldTable.ToDictionary(kv => kv.Key, kv => kv.Key switch
    {
        "<State>k__BackingField" or "<Cards>k__BackingField" => "guessed", "<Pending>k__BackingField" => "asked anew", "_log" => "extract", "_imagined" => "own", "_preview" => "fresh",
        "_mustAct" => "copied", // (733.2c) as the question says it
        _ => kv.Value,
    }, StringComparer.Ordinal);

    // ------------------------------------------------------------------ the copy
    /// <summary>TEST-ONLY ablations (each shown failing in ImagineCopyTests): something that changes in place is shared by the two copies. Never set by engine code.</summary>
    [Flags] internal enum CopyAblation { None = 0, Log = 1, Slot = 2, Departed = 4, Group = 8 }
    internal static CopyAblation TestCopyAblation { get; set; }
    private static bool Shares(CopyAblation a) => (TestCopyAblation & a) != 0;

    /// <summary>Every instance field of GameEngine, by name, and what <see cref="CopyImagined"/> does with it (a test lists the fields by reflection and fails on one that isn't here; another looks through
    /// everything a shared field can hold for something that changes in place). shared: the same value or the same reference to something that never changes; cloned: it changes in place, so the copy has its
    /// own, lists too; fresh: kept answers, worked out again when asked; never: empty in every imagined game (no loops are proposed there, no marks kept); test: a TEST-ONLY seam, as the original has it.</summary>
    internal static IReadOnlyDictionary<string, string> CopiedFieldTable => new Dictionary<string, string[]>
    {
        ["shared"] = new[] { "<State>k__BackingField", "<Cards>k__BackingField", "<Pending>k__BackingField", "_imagined", "_seq", "_nextRequestId", "_damageDealtFor", "_preMove", "_sbaClean", "_mustAct",
            "_cast", "_castMove", "_castReversed", "_paying", "_pendingCopyChoice", "_decisionNote", "_activation", "_manaChoice", "_sourceChoice", "_optional", "_optionalAccepted", "_search", "_triggerTargets",
            "_sbaMark", "_sbaMarkRequest", "_czAnswers", "_myriad", "_groupAsk", "_effectChoice", "_asIfUnprotected" },
        ["cloned"] = new[] { "_log", "_pendingReplacement", "_sbaBatch", "_group", "_carriedDamage" },
        ["fresh"] = new[] { "_known", "_noTargets", "_boardMana" },
        ["never"] = new[] { "_preview", "_loop", "_marks", "_driving", "_answering" },
        ["test"] = SandboxFieldTable.Where(kv => kv.Value == "test").Select(kv => kv.Key).ToArray(),
    }.SelectMany(kv => kv.Value.Select(f => (f, kv.Key))).ToDictionary(x => x.f, x => x.Key, StringComparer.Ordinal);

    /// <summary>D129: an imagined game's twin, by <see cref="CopiedFieldTable"/>. It only reads this engine.</summary>
    internal GameEngine CopyImagined()
    {
        if (_imagined == null) throw new InvalidOperationException("Only an imagined game is copied.");
        var c = (GameEngine)MemberwiseClone();
        if (!Shares(CopyAblation.Log)) { c._log = new List<GameEvent>(_log.Count + 256); c._log.AddRange(_log); } // with room to go on
        if (_pendingReplacement != null && !Shares(CopyAblation.Slot)) c._pendingReplacement = new PendingReplacementSlot(_pendingReplacement.Resume);
        if (_sbaBatch != null && !Shares(CopyAblation.Departed)) { c._sbaBatch = new SbaBatch { S0 = _sbaBatch.S0, Members = _sbaBatch.Members }; c._sbaBatch.Departed.AddRange(_sbaBatch.Departed); }
        if (_group is { } g && !Shares(CopyAblation.Group))
        {
            c._group = new TriggerGroup { Kind = g.Kind, S0 = g.S0, LookBack = g.LookBack, DealingId = g.DealingId };
            c._group.Moves.AddRange(g.Moves); c._group.Created.AddRange(g.Created); c._group.Damage.AddRange(g.Damage); c._group.Queued.AddRange(g.Queued);
        }
        if (_carriedDamage != null) c._carriedDamage = new List<DamageDealtEvent>(_carriedDamage);
        c._known = null; c._noTargets = null; c._boardMana = null;
        c._marks = new List<LoopMark>();
        return c;
    }

    private string? ImagineNotAllowed(int seat)
    {
        if (seat < 0 || seat >= State.Players.Length) return $"No seat {seat}.";
        if (State.IsGameOver) return "The game is over.";
        if (Pending is not (PriorityActionRequest or DeclareAttackersRequest or DeclareBlockersRequest) || Pending.PlayerIndex != seat)
            return "A game can be imagined only while this seat has priority, declares attackers or declares blockers.";
        if (OpenStaging() != null) return "A game can't be imagined in the middle of a step.";
        return null;
    }

    /// <summary>Runner twin of <see cref="PlayerSeat.Imagine"/>.</summary>
    public ImagineResult ImagineFor(int seat, Guess guess)
    {
        if (ImagineNotAllowed(seat) is string why) return new(null, why);
        if (guess?.Definitions == null) return new(null, "The guess has no Definitions.");
        var seats = new SeatGuess?[State.Players.Length];
        foreach (var g in guess.Seats.IsDefault ? ImmutableArray<SeatGuess>.Empty : guess.Seats)
        {
            if (g == null || g.Seat < 0 || g.Seat >= seats.Length) return new(null, $"The guess names seat {g?.Seat}: no such seat.");
            if (seats[g.Seat] != null) return new(null, $"The guess names seat {g.Seat} twice.");
            seats[g.Seat] = g;
        }
        var known = KnownToSeat(seat);
        var build = new ImaginedBuild(this, seat, seats);
        if (build.WrongLength() is string wrong) return new(null, wrong);
        if (DefinitionsFor(build.Named(), known, guess.Definitions, out var cards) is string bad) return new(null, bad);
        return new(new ImaginedGame(new GameEngine(this, seat, cards!, build, guess.Seed)), null);
    }

    private GameEngine(GameEngine real, int seat, CardDatabase cards, ImaginedBuild build, ulong seed) : this(cards)
    {
        State = build.State(seed, cards);
        _log = Ima(ImagineAblation.WholeLog) ? new List<GameEvent>(real._log) : real.PublicLog(seat);
        _seq = real._seq;
        _damageDealtFor = real._damageDealtFor;
        _imagined = new ImaginedFacts(build.Commanders);
        if (real.Pending is PriorityActionRequest asked)
        {
            if (asked.MustAct) _mustAct = (asked.PlayerIndex, _log.Count); // 733.2c
            _nextRequestId = asked.RequestId;
            EmitPriorityRequest(); // its offers name cards by id
        }
        else Pending = real.Pending; // attackers and blockers: permanents and players only
        _nextRequestId = real._nextRequestId;
    }

    // ------------------------------------------------------------------ the state
    /// <summary>The cards seat <c>Seat</c> may not see, made anew from the guess: id, definition, owner and zone, nothing else of the real ones.</summary>
    private sealed class ImaginedBuild
    {
        private readonly GameState _real;
        private readonly SeatGuess?[] _guess;
        private readonly int _seat;
        private readonly int? _top;
        private readonly ImmutableArray<int>[] _faceDown; // by owner, in the order of the exile zone
        public ImmutableDictionary<int, (int Owner, string DefinitionId)> Commanders { get; }

        public ImaginedBuild(GameEngine real, int seat, SeatGuess?[] guess)
        {
            (_real, _seat, _guess, _top) = (real.State, seat, guess, real.TopSeenBy(seat));
            _faceDown = _real.Players.Select(p => _real.Exile.Where(id => HiddenLink(_real, id) != null && _real.Objects.TryGetValue(id, out var o) && o.OwnerIndex == p.Index).ToImmutableArray()).ToArray();
            var first = new Dictionary<int, GameObject>();
            foreach (var (_, o) in _real.Objects) if (o.CommanderKey is int key && (!first.TryGetValue(key, out var was) || o.Id < was.Id)) first[key] = o; // as CommanderDefId
            Commanders = first.ToImmutableDictionary(kv => kv.Key, kv => (kv.Value.OwnerIndex, kv.Value.DefinitionId));
        }

        /// <summary>Whether the seat sees this card, which is in a library, a hand or face down in exile.</summary>
        private bool Seen(int id, GameObject o) => o.Zone switch
        {
            Zone.Hand => o.OwnerIndex == _seat,
            Zone.Library => id == _top,
            _ => HiddenLink(_real, id) is { } face && MayLook(face, _seat),
        };
        private IEnumerable<(ImmutableArray<int> Ids, ImmutableArray<string?> Said, string Zone, int Seat)> Zones()
        {
            foreach (var p in _real.Players)
            {
                var g = _guess[p.Index];
                yield return (p.Hand, g?.Hand ?? default, "hand", p.Index); yield return (p.Library, g?.Library ?? default, "library", p.Index); yield return (_faceDown[p.Index], g?.FaceDownExile ?? default, "face-down exile", p.Index);
            }
        }
        public string? WrongLength()
        {
            foreach (var z in Zones()) if (!z.Said.IsDefault && z.Said.Length != z.Ids.Length) return $"The guess for seat {z.Seat}'s {z.Zone} has {z.Said.Length} entries; the zone has {z.Ids.Length} cards.";
            return null;
        }
        /// <summary>The definitions the guess names for cards that the seat doesn't see.</summary>
        public IEnumerable<string> Named()
        {
            foreach (var z in Zones()) if (!z.Said.IsDefault) for (int i = 0; i < z.Ids.Length; i++) if (!string.IsNullOrEmpty(z.Said[i]) && !Seen(z.Ids[i], _real.Objects[z.Ids[i]])) yield return z.Said[i]!;
        }

        public GameState State(ulong seed, CardDatabase cards)
        {
            var renamed = new Dictionary<int, int>(); var made = new List<GameObject>(); int next = FirstImaginedId; var placed = new HashSet<int>();
            foreach (var z in Zones())
                for (int i = 0; i < z.Ids.Length; i++)
                {
                    int id = z.Ids[i]; var was = _real.Objects[id]; bool seen = Seen(id, was);
                    if (seen && was.Zone != Zone.Library) continue; // as it is, its id too
                    int nid = renamed[id] = Ima(ImagineAblation.RealIds) ? id : next++;
                    string? said = seen ? was.DefinitionId : z.Said.IsDefault || string.IsNullOrEmpty(z.Said[i]) ? null : z.Said[i];
                    int? key = seen || Ima(ImagineAblation.CommanderInPlace) ? was.CommanderKey : null; if (key is int k) placed.Add(k);
                    made.Add(new GameObject(nid, said != null ? cards.Get(said).Id : HiddenDefinitionId, was.OwnerIndex, was.OwnerIndex, was.Zone, CommanderKey: key));
                }
            // One pass over the real objects: what is public stays, what was made anew is added in place of the hidden cards (a table of its own, never the real one edited card by card).
            var objects = ImmutableDictionary.CreateBuilder<int, GameObject>();
            foreach (var (id, o) in _real.Objects) if (!renamed.ContainsKey(id)) { objects.Add(id, o); if (o.CommanderKey is int k) placed.Add(k); }
            // 903.3: who the commanders are is public, where one is in a hidden zone is not: the first card the guess makes of it (hand, library, exile), or none.
            if (!Ima(ImagineAblation.CommanderInPlace))
                foreach (var (key, c) in Commanders.OrderBy(kv => kv.Key))
                    if (!placed.Contains(key) && made.FindIndex(o => o.OwnerIndex == c.Owner && o.CommanderKey == null && string.Equals(o.DefinitionId, c.DefinitionId, StringComparison.OrdinalIgnoreCase)) is >= 0 and var at)
                        made[at] = made[at] with { CommanderKey = key };
            foreach (var o in made) objects.Add(o.Id, o);
            int New(int id) => renamed.GetValueOrDefault(id, id);
            return _real with
            {
                Objects = objects.ToImmutable(), Seed = seed, Rng = Ima(ImagineAblation.RealRandom) ? _real.Rng : RngState.FromSeed(seed),
                Players = _real.Players.Select(p => p with { Hand = p.Hand.Select(New).ToImmutableArray(), Library = p.Library.Select(New).ToImmutableArray() }).ToImmutableArray(),
                Exile = _real.Exile.Select(New).ToImmutableArray(),
                ExileLinks = _real.ExileLinks?.Select(l => l.FaceDown ? l with { ExiledIds = l.ExiledIds.Select(New).ToImmutableArray() } : l).ToImmutableList(),
                PlayPermissions = _real.PlayPermissions?.Select(p => p with { ObjectId = New(p.ObjectId) }).ToImmutableList(),
            };
        }
    }

    // ------------------------------------------------------------------ the definitions
    /// <summary>The members of a definition or of the state's records that name a definition; ImagineTests lists the others that look as if they did.</summary>
    internal static readonly ImmutableHashSet<string> DefinitionMembers = ImmutableHashSet.Create(StringComparer.Ordinal, "AdventureId", "AdventureOf", "BackFaceId", "CommanderDefId", "ConditionControlsDef", "CopiedDefId", "DefinitionId",
        "FrontFaceOf", "GrantedFrom", "IfControls", "IfControlsDef", "InsteadTokenId", "PartnerDefId", "PrepareId", "PrepareOf", "SourceDefId", "SourceDefinitionId", "SpellIdsCastThisTurn", "TokenId", "WhileControlsDef");
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, PropertyInfo[]> WalkedMembers = new();
    private static readonly ConditionalWeakTable<CardDefinition, string[]> NamedByCard = new();

    private static void CollectDefinitions(object? x, HashSet<string> into, string member, int depth = 0)
    {
        if (x is null || depth > 12) return;
        if (x is string s) { if (s.Length > 0 && DefinitionMembers.Contains(member)) into.Add(s); return; }
        var t = x.GetType();
        if (t.IsPrimitive || t.IsEnum) return;
        if (x is IEnumerable list) { if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ImmutableArray<>) && (bool)t.GetProperty("IsDefault")!.GetValue(x)!) return; foreach (var e in list) CollectDefinitions(e, into, member, depth + 1); return; }
        if (t.Assembly != typeof(GameState).Assembly) { if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(KeyValuePair<,>)) CollectDefinitions(t.GetProperty("Value")!.GetValue(x), into, member, depth + 1); return; }
        foreach (var p in WalkedMembers.GetOrAdd(t, static u => u.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0 && p.CanWrite && !p.PropertyType.IsPrimitive && !p.PropertyType.IsEnum).ToArray()))
            CollectDefinitions(p.GetValue(x), into, p.Name, depth + 1);
    }
    internal static string[] NamedBy(CardDefinition d) => NamedByCard.GetValue(d, static c => { var h = new HashSet<string>(StringComparer.Ordinal); CollectDefinitions(c, h, ""); h.Remove(c.Id); return h.ToArray(); });

    private static void Close(Dictionary<string, CardDefinition> have, IEnumerable<string> ids, CardDatabase from)
    {
        var todo = new Stack<string>(ids);
        while (todo.Count > 0)
            if (todo.Pop() is var id && !have.ContainsKey(id) && from.TryGet(id, out var d) && d != null) { have[id] = d; foreach (var n in NamedBy(d)) todo.Push(n); }
    }

    /// <summary>The definitions this seat may know (its own deck list, everything public), with those the public records name, closed over what each card names.</summary>
    private Dictionary<string, CardDefinition> KnownToSeat(int seat)
    {
        var ids = new HashSet<string>(KnownDefinitions(seat), StringComparer.OrdinalIgnoreCase);
        foreach (var o in State.Objects.Values) if (o.Zone is Zone.Battlefield or Zone.Stack) { ids.Add(o.DefinitionId); }
        CollectDefinitions(State with { Objects = ImmutableDictionary<int, GameObject>.Empty }, ids, "");
        var have = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        Close(have, ids, Cards);
        return have;
    }

    /// <summary>The imagined game's database: what the seat may know, then what the guess names from its own Definitions. The real game's database is never asked for a name of the guess.
    /// Returns why the guess is refused: a name that is in neither (the same words whether or not the real game has such a card), or a card that the guess's own Definitions give as one the engine
    /// doesn't support (read there only), which would be offered and then refused at the cast.</summary>
    private string? DefinitionsFor(IEnumerable<string> named, Dictionary<string, CardDefinition> known, CardDatabase handed, out CardDatabase? cards)
    {
        cards = null; var have = new Dictionary<string, CardDefinition>(known, StringComparer.OrdinalIgnoreCase);
        have[HiddenDefinitionId] = new CardDefinition(HiddenDefinitionId, "a hidden card", "", null, null, null, "") { Supported = false, UnsupportedReason = "nobody said what this card is" }; // so no effect lets anyone cast it
        foreach (var id in named.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (Ima(ImagineAblation.RealDatabase)) Close(have, new[] { id }, Cards);
            Close(have, new[] { id }, handed);
            if (!have.ContainsKey(id)) return $"The guess names \"{id}\", which is neither in its Definitions nor a card this seat can see.";
            if (handed.TryGet(id, out var said) && said is { Supported: false }) return $"The guess names \"{said.Name}\" ({said.Id}), a card the engine doesn't support.";
        }
        cards = new CardDatabase(have.Values.DistinctBy(d => d.Id, StringComparer.OrdinalIgnoreCase)); cards.WorkOutSwitches();
        return null;
    }

    // ------------------------------------------------------------------ the log
    /// <summary>What an imagined game's log keeps of the real one, by event type (ImagineTests fails on a type this doesn't name). keep: a public fact, as it is. public: a move, when a public zone is
    /// at one end (<see cref="PublicPart"/>). random: a public result without the random state after it. drop: it holds something hidden, or nothing the engine reads again.</summary>
    internal static readonly IReadOnlyDictionary<Type, string> ImaginedLogTable = new Dictionary<Type, string>
    {
        [typeof(GameCreatedEvent)] = "drop", [typeof(CardsRevealedEvent)] = "drop", [typeof(LibraryShuffledEvent)] = "drop", [typeof(DecisionLoggedEvent)] = "drop", [typeof(CardDrawnEvent)] = "drop", [typeof(CardRevealedEvent)] = "drop",
        [typeof(LibraryScriedEvent)] = "drop", [typeof(LibraryBottomedEvent)] = "drop", [typeof(RandomChosenEvent)] = "drop", [typeof(ExileLinkCreatedEvent)] = "public", [typeof(ObjectMovedZoneEvent)] = "public",
        [typeof(CoinFlippedEvent)] = "random", [typeof(DiceRolledEvent)] = "random", [typeof(ReplacementAppliedEvent)] = "public",
        [typeof(MulliganTakenEvent)] = "keep", [typeof(MulliganKeptEvent)] = "keep", [typeof(ActivationReversedEvent)] = "keep", [typeof(AttackReversedEvent)] = "keep", [typeof(TurnStartedEvent)] = "keep", [typeof(PlayerTurnBeganEvent)] = "keep",
        [typeof(AbilityActivatedEvent)] = "keep", [typeof(ManaAbilityActivatedEvent)] = "keep", [typeof(StepAdvancedEvent)] = "keep", [typeof(ManaAddedEvent)] = "keep", [typeof(ManaPoolSetEvent)] = "keep", [typeof(ObjectTappedEvent)] = "keep",
        [typeof(AttachedEvent)] = "keep", [typeof(UntapAllEvent)] = "keep", [typeof(PermanentExertedEvent)] = "keep", [typeof(PermanentGoadedEvent)] = "keep", [typeof(CombatDamageWithheldEvent)] = "keep", [typeof(AttackBarredEvent)] = "keep",
        [typeof(DrawAttemptedEmptyEvent)] = "keep", [typeof(LandPlayedEvent)] = "keep", [typeof(SpellCastEvent)] = "keep", [typeof(PlayPermissionGrantedEvent)] = "keep", [typeof(PlayPermissionEndedEvent)] = "keep", [typeof(TriggerQueuedEvent)] = "keep",
        [typeof(TriggerPlacedEvent)] = "keep", [typeof(TriggerDroppedEvent)] = "keep", [typeof(SpellResolvedEvent)] = "keep", [typeof(DelayedTriggerCreatedEvent)] = "keep", [typeof(DelayedTriggerFiredEvent)] = "keep", [typeof(ContinuousCreatedEvent)] = "keep",
        [typeof(ContinuousExpiredEvent)] = "keep", [typeof(ContinuousRetiredEvent)] = "keep", [typeof(ReplacementCreatedEvent)] = "keep", [typeof(ReplacementExpiredEvent)] = "keep", [typeof(ReplacementRetiredEvent)] = "keep", [typeof(CopiedEvent)] = "keep",
        [typeof(CopyRetiredEvent)] = "keep", [typeof(SpellCopiedEvent)] = "keep", [typeof(AbilityCopiedEvent)] = "keep", [typeof(TargetsChangedEvent)] = "keep", [typeof(AttackersDeclaredEvent)] = "keep", [typeof(BlockersDeclaredEvent)] = "keep",
        [typeof(BlockerOrderEvent)] = "keep", [typeof(RemovedFromCombatEvent)] = "keep", [typeof(FirstStrikeStepBeganEvent)] = "keep", [typeof(DamageDealtEvent)] = "keep", [typeof(TokenCreatedEvent)] = "keep", [typeof(CounterChangedEvent)] = "keep",
        [typeof(LifeChangedEvent)] = "keep", [typeof(DamageMarkedEvent)] = "keep", [typeof(PlayerLostEvent)] = "keep", [typeof(PlayerLeftEvent)] = "keep", [typeof(MonarchEvent)] = "keep", [typeof(PriorityPassedEvent)] = "keep", [typeof(PriorityResetEvent)] = "keep",
        [typeof(TransformedEvent)] = "keep", [typeof(ExtraTurnAddedEvent)] = "keep", [typeof(StepSkippedEvent)] = "keep", [typeof(LoopProposedEvent)] = "keep", [typeof(LoopEndedEvent)] = "keep", [typeof(CastProhibitedEvent)] = "keep",
        [typeof(PlayerCounterChangedEvent)] = "keep", [typeof(EnduringStoryEvent)] = "keep", [typeof(AdditionalLandEvent)] = "keep", [typeof(ExtraPhaseAddedEvent)] = "keep", [typeof(AttackerAddedEvent)] = "keep", [typeof(ExileLookerAddedEvent)] = "keep",
        [typeof(ExileLinkEndedEvent)] = "keep", [typeof(BlockRequirementCreatedEvent)] = "keep", [typeof(BlockAllRequirementCreatedEvent)] = "keep", [typeof(PlayerHexproofEvent)] = "keep", [typeof(StateBasedActionsEvent)] = "keep", [typeof(TokenCeasedEvent)] = "keep",
        [typeof(CommanderReturnDeclinedEvent)] = "keep", [typeof(GameEndedEvent)] = "keep", [typeof(ClassLevelChangedEvent)] = "keep", [typeof(PreparedEvent)] = "keep", [typeof(UnpreparedEvent)] = "keep", [typeof(AttackTaxedEvent)] = "keep",
    };

    /// <summary>The log an imagined game begins with: the events keep their numbers (EventAt finds them by number).</summary>
    private List<GameEvent> PublicLog(int seat)
    {
        var faceDown = new HashSet<int>(); // 406.3
        foreach (var e in _log) if (e is ExileLinkCreatedEvent { FaceDown: true } l) foreach (int id in l.ExiledIds) faceDown.Add(id);
        var kept = new List<GameEvent>(_log.Count);
        foreach (var e in _log)
            if (ImaginedLogTable[e.GetType()] switch { "keep" => e, "public" or "random" => PublicPart(e, seat, faceDown), _ => null } is { } k) kept.Add(k);
        return kept;
    }

    private static GameEvent? PublicPart(GameEvent e, int seat, HashSet<int> faceDown)
    {
        switch (e)
        {
            case CoinFlippedEvent c: return c with { NewRngS = 0 };
            case DiceRolledEvent d: return d with { NewRngS = 0 };
            case ReplacementAppliedEvent r: return r with { Note = "" }; // the note may name a hidden card's id (O-37)
            case ExileLinkCreatedEvent l: return l.FaceDown ? null : l;
            case ObjectMovedZoneEvent m:
                // A hand's own player knows its ids; a library's nobody does. A move between two hidden zones, or into or out of face-down exile unseen, isn't here; of one with a public end the other id goes.
                bool HiddenAt(Zone z, int id) => z == Zone.Library || z == Zone.Hand && m.NewObject.OwnerIndex != seat || z == Zone.Exile && faceDown.Contains(id);
                bool from = HiddenAt(m.FromZone, m.OldObjectId), to = HiddenAt(m.NewObject.Zone, m.NewObject.Id);
                if (from && (to || m.NewObject.Zone == Zone.Hand) || to && m.FromZone == Zone.Hand) return null;
                return from ? m with { OldObjectId = 0 } : to ? m with { NewObject = m.NewObject with { Id = 0 } } : m;
            default: return e;
        }
    }
}
