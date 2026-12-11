using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Slice 6 (ruling eb69afd, milestone 1 item 5): the four real Commander decks, as the compiler published them
/// (relay `compiler-decks-cb453d1`, vendored byte-for-byte in `decks/`), played against each other with the fuzz's random legal
/// decisions. Item 0: the relay's SHA256SUMS. Item 1 (R-5(b), first piece): every compiled card loads through the engine's loader and
/// passes check-card; each list sums to 100; the stamps equal the engine's. Item 2: unsupported lines become basics of the commander's
/// colour identity. Item 3: seeds 0-9, ValidateState every step, replay equality, and every seed run twice gives the same log digest.</summary>
public static class DeckGameTests
{
    /// <summary>Seat order (ruling eb69afd item 3).</summary>
    internal static readonly string[] Seats = { "dain", "frodo", "slow_samurai", "vrondiss" };
    private const string Dir = "src/MtgEngine.Tests/decks/";
    /// <summary>The game's own streams, disjoint from every stream the fuzz uses (its 1000 games: decision streams seed+7919 for
    /// seeds 0-999, deck streams seed*31/37/41+p, engine seeds 0-999; the command-zone arm: engine seeds 20000-20199).</summary>
    internal const int DecisionStreamBase = 5_000_000;
    /// <summary>0.3.32: the engine version the vendored relay (`compiler-decks-cb453d1`) was compiled for; DSL 0.24 since.</summary>
    internal const string VendoredEngineStamp = "0.3.31";
    /// <summary>0.3.36: the vendored relay's DSL stamp. An additive schema bump (I13) leaves an older relay valid (its files keep
    /// their verdicts); the stamp must be one this engine accepts, and a new relay is vendored with its own stamp.</summary>
    internal const string VendoredDslStamp = "0.24";
    internal const ulong EngineSeedBase = 40_000;

    internal sealed record Line(string Name, int Count, string Status);
    internal sealed record Deck(string File, string Engine, string Dsl, string Commander, string[] ColorIdentity, List<Line> List,
        List<string> CardsRaw, Dictionary<string, string> IdByName);

    internal static string Path_(string file) => V06GridTests.RepoFile(Dir + file);

    internal static Deck Read(string seat)
    {
        string file = seat + ".json";
        using var doc = JsonDocument.Parse(File.ReadAllText(Path_(file)));
        var r = doc.RootElement;
        var list = r.GetProperty("list").EnumerateArray()
            .Select(l => new Line(l.GetProperty("name").GetString()!, l.GetProperty("count").GetInt32(), l.GetProperty("status").GetString()!)).ToList();
        var raw = r.GetProperty("cards").EnumerateArray().Select(c => c.GetRawText()).ToList();
        var ids = r.GetProperty("cards").EnumerateArray()
            .ToDictionary(c => c.GetProperty("name").GetString()!, c => c.GetProperty("id").GetString()!, StringComparer.Ordinal);
        return new Deck(file, r.GetProperty("engine").GetString()!, r.GetProperty("dsl").GetString()!, r.GetProperty("commander").GetString()!,
            r.GetProperty("colorIdentity").EnumerateArray().Select(x => x.GetString()!).ToArray(), list, raw, ids);
    }

    /// <summary>A list line's card: the part of the name before " // " (an Adventure card is `A // B` in `list`, `A` in `cards`).</summary>
    internal static string CardName(string listName) { int i = listName.IndexOf(" // ", StringComparison.Ordinal); return i < 0 ? listName : listName[..i]; }

    internal static string DocOf(Deck d, IEnumerable<string> cards) => "{\"schemaVersion\":\"" + d.Dsl + "\",\"cards\":[" + string.Join(",", cards) + "]}";

    /// <summary>Each deck's compiled cards through the engine's own loader (all of them, Adventures included).</summary>
    internal static IEnumerable<CardDefinition> LoadCards(Deck d) => DslLoader.LoadFromJson(DocOf(d, d.CardsRaw)).All;

    private static CardDatabase? _db;
    /// <summary>The engine's built-in set (its basics) overlaid with the four decks' compiled cards (a card shared by two decks is
    /// byte-identical in both: checked in Test_DG_R5b).</summary>
    internal static CardDatabase Db() => _db ??= BuildDb();
    private static CardDatabase BuildDb()
    {
        var merged = TestHelpers.Cards().All.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var seat in Seats) foreach (var c in LoadCards(Read(seat))) merged[c.Id] = c;
        return new CardDatabase(merged.Values);
    }

    // ---------------------------------------------------------------- item 0: the relay's sums
    [MtgTest]
    public static void Test_DG_Relay_Sha256Sums()
    {
        var lines = File.ReadAllLines(Path_("SHA256SUMS")).Where(l => l.Trim().Length > 0).ToList();
        Assert.Equal(4, lines.Count, "four deck files listed");
        foreach (var l in lines)
        {
            var parts = l.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            string want = parts[0], file = parts[1].Trim().TrimStart('*');
            string got = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path_(file)))).ToLowerInvariant();
            Assert.Equal(want, got, "sha256 of " + file);
        }
        Assert.Contains(File.ReadAllText(Path_("SOURCE.txt")), "cb453d1");
        Assert.True(Seats.All(s => lines.Any(l => l.EndsWith(s + ".json", StringComparison.Ordinal))), "every seat's deck is in the sums");
    }

    // ---------------------------------------------------------------- item 1: R-5(b), first piece
    /// <summary>Each compiled card loads (supported) and passes check-card; the list sums to 100; every supported line has its card;
    /// the DSL stamp is the vendored relay's and one the engine accepts (0.3.36), the engine stamp the vendored relay's (0.3.32). A failure is a finding for the compiler (named
    /// by card), not something to patch here.</summary>
    [MtgTest]
    public static void Test_DG_R5b_CardsLoadPassCheckCard_ListsSumTo100_Stamps()
    {
        var findings = new List<string>();
        var shared = new Dictionary<string, (string Deck, string Raw)>(StringComparer.Ordinal);
        foreach (var seat in Seats)
        {
            var d = Read(seat);
            if (d.Dsl != VendoredDslStamp) findings.Add($"{d.File}: dsl stamp {d.Dsl} != the vendored relay's {VendoredDslStamp}");
            if (!DslVersion.Accepted.Contains(d.Dsl)) findings.Add($"{d.File}: dsl stamp {d.Dsl} not accepted by engine DSL {DslVersion.Supported}");
            // 0.3.32: an engine cut without a DSL change leaves the vendored relay valid; its stamp is the engine it was compiled for
            // (VendoredEngineStamp), and the DSL stamp above stays strict. A new relay is vendored with its own stamp.
            if (d.Engine != VendoredEngineStamp) findings.Add($"{d.File}: engine stamp {d.Engine} != the vendored relay's {VendoredEngineStamp}");
            int sum = d.List.Sum(l => l.Count);
            if (sum != 100) findings.Add($"{d.File}: list counts sum to {sum}, not 100");
            foreach (var l in d.List.Where(l => l.Status == "supported"))
                if (!d.IdByName.ContainsKey(CardName(l.Name))) findings.Add($"{d.File}: supported line '{l.Name}' has no card in `cards`");
            foreach (var raw in d.CardsRaw)
            {
                using var cj = JsonDocument.Parse(raw);
                string id = cj.RootElement.GetProperty("id").GetString()!, name = cj.RootElement.GetProperty("name").GetString()!;
                if (shared.TryGetValue(id, out var prev) && prev.Raw != raw) findings.Add($"{d.File}: '{name}' ({id}) differs from {prev.Deck}'s");
                shared.TryAdd(id, (d.File, raw));
                var defs = DslLoader.LoadFromJson(DocOf(d, new[] { raw })).All.ToList();
                foreach (var def in defs.Where(x => !x.Supported)) findings.Add($"{d.File}: '{name}' does not load: {def.UnsupportedReason}");
                using var rep = JsonDocument.Parse(CheckCard.RunJson(DocOf(d, new[] { raw })));
                foreach (var res in rep.RootElement.GetProperty("results").EnumerateArray())
                    if (res.GetProperty("outcome").GetString() != "pass")
                        findings.Add($"{d.File}: '{name}' check-card {res.GetProperty("outcome").GetString()}: {res.GetProperty("reason").GetString()}");
            }
        }
        if (findings.Count > 0) throw new Exception("R-5(b) findings (for the compiler):\n  " + string.Join("\n  ", findings));
    }

    // ---------------------------------------------------------------- item 2: the stand-in rule
    internal static readonly Dictionary<string, string> BasicName = new(StringComparer.Ordinal)
        { ["W"] = "Plains", ["U"] = "Island", ["B"] = "Swamp", ["R"] = "Mountain", ["G"] = "Forest" };

    internal sealed record Built(List<string> Library, string CommanderId, int ReplacedLines, Dictionary<string, int> ReplacedCopiesByBasic,
        Dictionary<string, string> BasicSource);

    /// <summary>The 99 and the commander. Every copy of a line that is not `supported` becomes a basic of the commander's colour
    /// identity: one colour, that basic; two, alternating in decklist order from the first colour in `colorIdentity`, counted copy by
    /// copy over the replaced copies of the whole deck. The deck's own compiled basic if `cards` has it, else the engine's built-in.
    /// An unsupported commander is never replaced: it fails with the deck's name.</summary>
    internal static Built Build(Deck d)
    {
        var cmdLine = d.List.Single(l => CardName(l.Name) == d.Commander);
        if (cmdLine.Status != "supported" || !d.IdByName.ContainsKey(d.Commander))
            throw new Exception($"{d.File}: commander '{d.Commander}' is not supported ({cmdLine.Status}); the deck can't be played");
        Assert.True(d.ColorIdentity.Length is 1 or 2, $"{d.File}: colour identity {d.ColorIdentity.Length} (the rule covers one or two)");
        var builtIns = TestHelpers.Cards();
        var source = new Dictionary<string, string>(StringComparer.Ordinal);
        string BasicId(string colour)
        {
            string name = BasicName[colour];
            if (d.IdByName.TryGetValue(name, out var own)) { source[name] = "deck"; return own; }
            var b = builtIns.All.First(c => c.Name == name);
            source[name] = "engine built-in"; return b.Id;
        }
        var lib = new List<string>();
        var byBasic = new Dictionary<string, int>(StringComparer.Ordinal);
        int k = 0, lines = 0; string cmdId = d.IdByName[d.Commander];
        foreach (var l in d.List)
        {
            if (l.Status == "supported")
            {
                string id = d.IdByName[CardName(l.Name)];
                int n = l.Count - (id == cmdId ? 1 : 0);
                for (int i = 0; i < n; i++) lib.Add(id);
                continue;
            }
            lines++;
            for (int i = 0; i < l.Count; i++, k++)
            {
                string colour = d.ColorIdentity[k % d.ColorIdentity.Length];
                string id = BasicId(colour);
                lib.Add(id);
                byBasic[BasicName[colour]] = byBasic.GetValueOrDefault(BasicName[colour]) + 1;
            }
        }
        Assert.Equal(99, lib.Count, d.File + ": 99 in the library plus the commander");
        return new Built(lib, cmdId, lines, byBasic, source);
    }

    [MtgTest]
    public static void Test_DG_StandIns_100Cards_ByColourIdentity()
    {
        foreach (var seat in Seats)
        {
            var d = Read(seat);
            var b = Build(d);
            int replacedCopies = d.List.Where(l => l.Status != "supported").Sum(l => l.Count);
            Assert.Equal(replacedCopies, b.ReplacedCopiesByBasic.Values.Sum(), seat + ": every unsupported copy replaced");
            if (d.ColorIdentity.Length == 2)
            {
                int first = b.ReplacedCopiesByBasic.GetValueOrDefault(BasicName[d.ColorIdentity[0]]);
                Assert.Equal((replacedCopies + 1) / 2, first, seat + ": alternating, first colour first");
            }
            Console.WriteLine($"  DG-STANDIN {seat}: lines={b.ReplacedLines} copies={replacedCopies} "
                + string.Join(" ", b.ReplacedCopiesByBasic.OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Value}"))
                + " source=" + string.Join(",", b.BasicSource.OrderBy(x => x.Key).Select(x => $"{x.Key}:{x.Value}")));
        }
        // The commander rule: a deck whose commander line is not supported fails with its name.
        var dd = Read("dain");
        var broken = dd with { List = dd.List.Select(l => CardName(l.Name) == dd.Commander ? l with { Status = "residue" } : l).ToList() };
        try { Build(broken); Assert.Fail("an unsupported commander must fail"); }
        catch (Exception ex) when (ex.Message.Contains("commander")) { Assert.Contains(ex.Message, "dain.json"); }
    }

    // ---------------------------------------------------------------- item 3: the game
    internal sealed record CmdStats(int Cast, int Attacked, int Died, int ReturnedToCommand);
    internal sealed record GameResult(ulong Seed, int Turns, int Events, string Ending, CmdStats[] Commanders, string LogDigest, List<GameEvent> Log);

    internal static GameEngine NewGame(ulong seed)
    {
        var built = Seats.Select(s => Build(Read(s))).ToList();
        return GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 4, Decklists = built.Select(b => b.Library).ToList(), Seed = EngineSeedBase + seed, Cards = Db(),
            CommandZone = built.Select(b => new List<string> { b.CommanderId }).ToList(), StartingLife = 40,
        });
    }

    /// <summary>One game: the fuzz's random legal decisions (FuzzTests.RandomDecision) from the game's own stream, the fuzz's caps
    /// (60 turns, 4000 steps, the log cap), FuzzTests.ValidateState after every step and at the end, replay-from-log equality.</summary>
    internal static GameResult Play(ulong seed)
    {
        var eng = NewGame(seed);
        var rng = new Random(unchecked(DecisionStreamBase + (int)seed));
        var seen = new FuzzTests.LoopSeen();
        int steps = 0;
        try
        {
            while (!eng.State.IsGameOver && eng.State.TurnNumber <= 60 && steps++ < 4000 && eng.Log.Count < FuzzTests.LogCap)
            {
                var pend = eng.Pending;
                if (pend == null) break;
                FuzzTests.RandomDecision(eng, pend, rng, seed, seen);
                FuzzTests.ValidateState(eng);
            }
            FuzzTests.ValidateState(eng);
            var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
            if (!GameSerialization.StatesEqual(eng.State, rebuilt)) throw new Exception("replay-from-log mismatch (I4, I8)");
        }
        catch (Exception ex)
        {
            var tail = eng.Log.Skip(Math.Max(0, eng.Log.Count - 20)).Select(e => "    " + e);
            throw new Exception($"four-deck seed {seed}: {ex.Message}\n  last 20 log lines:\n{string.Join("\n", tail)}", ex);
        }
        string ending = eng.State.IsGameOver
            ? "won by " + (eng.Log.OfType<GameEndedEvent>().LastOrDefault()?.Winner is int w ? Seats[w] : "nobody (draw)")
            : eng.State.TurnNumber > 60 ? "turn cap" : eng.Log.Count >= FuzzTests.LogCap ? "log cap" : steps > 4000 ? "step cap" : "no decision pending";
        var cmds = Enumerable.Range(0, 4).Select(p => Stats(eng, p, Seats.Select(s => Build(Read(s)).CommanderId).ElementAt(p))).ToArray();
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(GameSerialization.LogToJson(eng.Log.ToList()))));
        return new GameResult(seed, eng.State.TurnNumber, eng.Log.Count, ending, cmds, digest, eng.Log.ToList());
    }

    /// <summary>Plain counts from the log: casts of the commander, attack declarations naming it, moves battlefield→graveyard, moves
    /// into the command zone.</summary>
    internal static CmdStats Stats(GameEngine eng, int seat, string cmdId)
    {
        var moves = eng.Log.OfType<ObjectMovedZoneEvent>().Where(m => m.NewObject.DefinitionId == cmdId && m.NewObject.OwnerIndex == seat).ToList();
        var ids = moves.Select(m => m.NewObject.Id).Concat(moves.Select(m => m.OldObjectId)).ToHashSet();
        int cast = eng.Log.OfType<SpellCastEvent>().Count(c => c.DefinitionId == cmdId && c.Controller == seat);
        int attacked = eng.Log.OfType<AttackersDeclaredEvent>().Sum(a => a.Assignments.Count(x => ids.Contains(x.AttackerId)));
        int died = moves.Count(m => m.FromZone == Zone.Battlefield && m.NewObject.Zone == Zone.Graveyard);
        int ret = moves.Count(m => m.NewObject.Zone == Zone.Command);
        return new CmdStats(cast, attacked, died, ret);
    }

    [MtgTest]
    public static void Test_DG_FourDeckGame_Seeds0To9()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (ulong seed = 0; seed < 10; seed++)
        {
            var g = Play(seed);
            var again = Play(seed); // the same seed twice gives the same log (I1, I8)
            Assert.Equal(g.LogDigest, again.LogDigest, $"seed {seed}: log digest of a second run");
            Console.WriteLine($"  DG-GAME seed={seed} turns={g.Turns} events={g.Events} end={g.Ending} " + string.Join(" ",
                g.Commanders.Select((c, i) => $"{Seats[i]}:cast={c.Cast},att={c.Attacked},died={c.Died},cmd={c.ReturnedToCommand}")));
        }
        Console.WriteLine($"  DG-GAME secs={sw.Elapsed.TotalSeconds:F1}");
    }

    // ---------------------------------------------------------------- items 4-5: the commanders from the compiler's cards
    private static CardDatabase? _sdb;
    /// <summary>The scenario set (CostModifierTests: Plateau, the fetch, Test Bolt) overlaid with the four decks' compiled cards: the
    /// commander and the Equipment under test are the compiler's, not hand-written fixtures.</summary>
    internal static CardDatabase ScenarioDb() => _sdb ??= Overlay();
    private static CardDatabase Overlay()
    {
        var merged = CostModifierTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var seat in Seats) foreach (var c in LoadCards(Read(seat))) { Assert.True(c.Supported, $"setup: {c.Id} ({c.UnsupportedReason})"); merged[c.Id] = c; }
        return new CardDatabase(merged.Values);
    }
    private static int One(GameEngine eng, string id) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id);
    private static List<DamageDealtEvent> Hits(GameEngine eng, int from, int obj)
        => eng.Log.Skip(from).OfType<DamageDealtEvent>().Where(d => d.RecipientObjectId == obj).ToList();
    /// <summary>Player p's Main1 with priority and an empty stack, in a later turn than now.</summary>
    private static void TurnOf(GameEngine eng, int p)
    {
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, p, true) && e.State.TurnNumber > t0);
    }

    /// <summary>Item 4: `Frodo, Determined Hero` from frodo.json. Entering (with the deck's Vulshok Morningstar, mana value 2) fires its
    /// attach trigger. On its controller's turn 1 damage to it is prevented to 0 and no "damage dealt" consumer fires (615.6, 603.2g);
    /// on an opponent's turn the same damage is dealt, to the amount.</summary>
    [MtgTest]
    public static void Test_DG_Frodo_CompiledCard_AttachOnEnter_PreventsOnYourTurn_DealtOnTheirs()
    {
        void Run()
        {
            var eng = CostModifierTests.SetupWith(ScenarioDb(), "plains", 2, 6102, new[] { (0, new[] { "vulshok_morningstar", "frodo_determined_hero" }) },
                new[] { (1, "c_bolt") }, "c_bolt");
            int fr = One(eng, "frodo_determined_hero"), ms = One(eng, "vulshok_morningstar");
            Assert.True(eng.Log.OfType<TriggerQueuedEvent>().Any(q => q.Trigger.SourceObjectId == fr), "the enters trigger fired");
            Assert.True(eng.Log.OfType<AttachedEvent>().Any(a => a.AttachmentId == ms && a.NewHost is Target h && h.Id == fr), "Morningstar attached to Frodo");
            Assert.Equal(fr, eng.State.Objects[ms].AttachedTo?.Id ?? -1, "attached now");
            // Your turn: prevented.
            Assert.Equal(0, eng.State.ActivePlayer, "setup: Frodo's controller's turn");
            int mark = eng.Log.Count;
            LeaveForced.CastAt(eng, 0, "c_bolt", fr, TargetType.Permanent);
            TestHelpers.ResolveAll(eng);
            var hits = Hits(eng, mark, fr);
            Assert.Equal(1, hits.Count, "one damage event");
            Assert.Equal(0, hits[0].Amount, "your turn: prevented to 0");
            Assert.Equal(0, eng.State.Objects[fr].Damage, "no marked damage");
            Assert.True(eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(a => a.Kind == "preventDamage"), "Frodo's prevention applied");
            Assert.False(eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Any(), "no damage-dealt consumer fires (603.2g)");
            CostModifierTests.Finish(eng);
            // Their turn: dealt.
            for (int i = 0; i < 12 && TestHelpers.HandCardOf(eng, 1, "c_bolt") < 0; i++) TurnOf(eng, 1);
            if (eng.State.ActivePlayer != 1) TurnOf(eng, 1);
            Assert.True(TestHelpers.HandCardOf(eng, 1, "c_bolt") >= 0, "setup: the opponent drew a bolt");
            fr = One(eng, "frodo_determined_hero");
            TestHelpers.PlayLandThenTapAll(eng, 1); // the scripted passes play no lands for the opponent: one Plains pays {W}
            mark = eng.Log.Count;
            LeaveForced.CastAt(eng, 1, "c_bolt", fr, TargetType.Permanent);
            TestHelpers.ResolveAll(eng);
            Assert.Equal(1, Hits(eng, mark, fr).Single().Amount, "their turn: dealt, to the amount");
            Assert.Equal(1, eng.State.Objects[fr].Damage, "marked");
            Assert.True(eng.State.Battlefield.Contains(fr), "survives (toughness 2, +2 from the Morningstar)");
            Assert.False(eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(), "no prevention on their turn");
            CostModifierTests.Finish(eng);
        }
        Run();
        // Ablation: the gate read as always true (prevented on their turn too) must fail this test.
        ReplacementEngine.TestPreventAblation = ReplacementEngine.PreventAblation.GateIgnoresTurn;
        bool failed = false;
        try { Run(); } catch (Exception ex) { failed = true; Console.WriteLine("  DG-ABLATION GateIgnoresTurn: " + ex.Message.Split('\n')[0]); }
        finally { ReplacementEngine.TestPreventAblation = ReplacementEngine.PreventAblation.None; }
        Assert.True(failed, "ablation GateIgnoresTurn: the ablated run passed");
    }

    /// <summary>Item 5: `Dáin of the Ancient Halls` from dain.json, with the deck's Dwarven Mauler: when Dáin attacks, it deals damage
    /// equal to the number of Dwarves you control (2) to each opponent (both of them, in a three-player game).</summary>
    [MtgTest]
    public static void Test_DG_Dain_CompiledCard_AttackTrigger_DwarfCountToEachOpponent()
    {
        var eng = CostModifierTests.SetupWith(ScenarioDb(), "plateau", 3, 6201, new[] { (0, new[] { "dain_of_the_ancient_halls", "dwarven_mauler" }) },
            Array.Empty<(int, string)>());
        int dain = One(eng, "dain_of_the_ancient_halls");
        var dar = TestHelpers.PassToDeclare(eng, 0);
        int mark = eng.Log.Count;
        int life1 = eng.State.Players[1].Life, life2 = eng.State.Players[2].Life;
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(dain, 1)))));
        TestHelpers.ResolveAll(eng);
        var trig = eng.Log.Skip(mark).OfType<DamageDealtEvent>().Where(d => d.SourceObjectId == dain && !d.IsCombat).ToList();
        Assert.Equal(2, trig.Count, "one event per opponent");
        Assert.True(trig.All(d => d.Amount == 2), "two Dwarves: Dáin and the Mauler");
        Assert.True(trig.Select(d => d.RecipientPlayerIndex ?? -1).OrderBy(x => x).SequenceEqual(new[] { 1, 2 }), "each opponent");
        Assert.Equal(life1 - 2, eng.State.Players[1].Life);
        Assert.Equal(life2 - 2, eng.State.Players[2].Life);
        TestHelpers.FinishCombat(eng);
        CostModifierTests.Finish(eng);
    }

    /// <summary>Item 5: `Vrondiss, Rage of Ancients` from vrondiss.json: dealt damage, it makes the 5/4 red and green Dragon Spirit token
    /// ("you may": yes), whose own "when this deals damage, sacrifice it" trigger fires the turn it deals combat damage.</summary>
    [MtgTest]
    public static void Test_DG_Vrondiss_CompiledCard_DealtDamage_Token_SacrificesOnDamage()
    {
        var eng = CostModifierTests.SetupWith(ScenarioDb(), "plateau", 2, 6302, new[] { (0, new[] { "vrondiss_rage_of_ancients" }) },
            Array.Empty<(int, string)>(), "c_bolt");
        int vr = One(eng, "vrondiss_rage_of_ancients");
        int mark = eng.Log.Count;
        LeaveForced.CastAt(eng, 0, "c_bolt", vr, TargetType.Permanent);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(1, Hits(eng, mark, vr).Single().Amount, "Vrondiss is dealt 1");
        var tok = eng.Log.Skip(mark).OfType<TokenCreatedEvent>().Single().Token;
        var td = eng.Cards.Get(tok.DefinitionId);
        Assert.Equal("Dragon Spirit", td.Name);
        Assert.True(td.Power == 5 && td.Toughness == 4, "5/4");
        Assert.True(eng.State.Battlefield.Contains(tok.Id), "on the battlefield");
        CostModifierTests.Finish(eng);
        // Next turn of its controller: it attacks, deals combat damage, and its own trigger sacrifices it.
        TurnOf(eng, 0);
        var dar = TestHelpers.PassToDeclare(eng, 0);
        Assert.True(dar.LegalAttackers.Any(a => a.CreatureId == tok.Id), "the token can attack");
        mark = eng.Log.Count;
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(tok.Id, 1)))));
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.Skip(mark).OfType<DamageDealtEvent>().Any(d => d.SourceObjectId == tok.Id && d.IsCombat && d.Amount == 5), "5 combat damage");
        Assert.True(eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Any(q => q.Trigger.SourceObjectId == tok.Id), "its own trigger");
        Assert.True(eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == tok.Id && m.FromZone == Zone.Battlefield), "sacrificed");
        Assert.False(eng.State.Battlefield.Contains(tok.Id), "gone");
        CostModifierTests.Finish(eng);
    }
}
