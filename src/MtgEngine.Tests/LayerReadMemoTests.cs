using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>D115 (I10): what the layers work out for one state is kept beside that state, and what a seat may know is kept while nothing it depends on has
/// changed. Both change speed only: every answer is the one worked out anew. Every scenario ends with ValidateState and replay equality (Done).</summary>
public static class LayerReadMemoTests
{
    // ------------------------------------------------------------------ cards
    private const string Each = "\"mode\":\"each\",\"of\":\"permanent\"", Gone = ",\"duration\":\"whileSourceRemains\"}";
    private static string Hurt(int n) => "{\"node\":\"damage\",\"amount\":" + n + ",\"target\":{" + Each + ",\"types\":[\"Creature\"]}}";
    private const string Treasure = "{\"node\":\"createToken\",\"predefined\":\"Treasure\",\"count\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}";
    private static string With(string abilities, string more = "") => more + ",\"abilities\":[" + abilities + "]";
    private static string WhileArtifact(string node, string what) => "{\"kind\":\"static\",\"static\":\"" + node + "\"," + what
        + ",\"affected\":{\"self\":true},\"duration\":\"asLongAs\",\"while\":{\"condition\":\"controls\",\"selector\":{\"of\":\"permanent\",\"types\":[\"Artifact\"]}}}";
    private static readonly string[] Cards =
    {
        ModesTests.Cr("lm_lord", 1, 1, With("{\"kind\":\"static\",\"static\":\"modifyPT\",\"power\":1,\"toughness\":1,\"affected\":{" + Each + ",\"controller\":\"you\",\"types\":[\"Creature\"],\"other\":true}" + Gone)),
        ModesTests.Cr("lm_grunt", 1, 1), ModesTests.Cr("lm_secret", 1, 7),
        // "As long as you control an artifact, this creature gets +2/+2 and has vigilance."
        ModesTests.Cr("lm_keen", 2, 2, With(WhileArtifact("modifyPT", "\"power\":2,\"toughness\":2") + "," + WhileArtifact("grantKeyword", "\"keyword\":\"vigilance\""))),
        ModesTests.C("lm_sweep", "Instant", ModesTests.Sp("\"effects\":[" + Hurt(1) + "]")),
        // "Create a Treasure token. Then ~ deals 3 damage to each creature." (both modes, in their order: 700.2)
        ModesTests.C("lm_flash", "Instant", ModesTests.Sp("\"modes\":{\"least\":2,\"most\":2,\"list\":[{\"effects\":[" + Treasure + "]},{\"effects\":[" + Hurt(3) + "]}]}")),
        // "When ~ enters, create a Treasure token, then destroy all artifacts."
        ModesTests.C("lm_forge", "Enchantment", With("{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[" + Treasure + ",{\"node\":\"destroy\",\"target\":{" + Each + ",\"types\":[\"Artifact\"]}}]}")),
    };
    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var all = ModesTests.DbM().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.43\",\"cards\":[" + string.Join(",", Cards) + "]}").All) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return new CardDatabase(all.Values);
    }
    private static GameEngine Game(ulong seed, (int P, string Id)[] perms, params string[] spells) => BoardOn(Db(), seed, new[] { 0, 0, 0 }, perms, spells);

    // ------------------------------------------------------------------ reading a state both ways
    private static string Bypassed(Func<string> read)
    {
        EffectHooks.BypassReadMemo = true;
        try { return read(); } finally { EffectHooks.BypassReadMemo = false; }
    }
    /// <summary>Everything layers 2 to 7 say of every permanent.</summary>
    private static string Reads(GameState s, CardDatabase cards) => string.Join("\n", s.Battlefield.Select(id =>
    {
        var o = s.Objects[id];
        return $"{id} {EffectHooks.FullPower(o, s, cards)}/{EffectHooks.FullToughness(o, s, cards)} p{EffectHooks.DerivedController(o, s, cards)} {string.Join(",", EffectHooks.EffectiveKeywords(o, s, cards).Order(StringComparer.Ordinal))}"
            + $" {string.Join(",", EffectHooks.EffectiveColors(o, s, cards))} ward {string.Join(",", EffectHooks.WardCosts(o, s, cards))}";
    }));
    /// <summary>Folds the log event by event: in every state inside every resolution, what the memo says is what is worked out anew.</summary>
    private static void EveryState(GameEngine eng, Action<GameState>? each = null)
    {
        var log = eng.Log; var s = GameEngine.RebuildFromLog(new[] { log[0] });
        for (int i = 1; i < log.Count; i++)
        {
            s = EventApplier.Apply(s, log[i]);
            string first = Reads(s, eng.Cards); Assert.Equal(first, Reads(s, eng.Cards), "asked again");
            Assert.Equal(Bypassed(() => Reads(s, eng.Cards)), first, $"after event {i} ({log[i].GetType().Name}): the memo and the layers agree");
            each?.Invoke(s);
        }
    }

    /// <summary>A question about a changed copy of an object ("what would it be with two more counters?") is answered for the copy: what was kept for the state's own object isn't its answer.</summary>
    [MtgTest]
    public static void Test_LayerReadMemo_ChangedCopyOfAnObject()
    {
        var eng = Game(90, new[] { (0, "lm_lord"), (0, "lm_grunt") }); var s = eng.State; var own = O(eng, One(eng, "lm_grunt", 0)); var copy = own with { PlusOneCounters = 2 };
        string Says(GameObject o) => $"{EffectHooks.FullPower(o, s, eng.Cards)}/{EffectHooks.FullToughness(o, s, eng.Cards)}";
        Assert.Equal("2/2", Says(own), "with the lord"); Assert.Equal("4/4", Says(copy), "two more counters"); Assert.Equal(Bypassed(() => Says(copy)), Says(copy), "as worked out anew"); Assert.Equal("2/2", Says(own), "itself, still"); Done(eng);
    }

    // ------------------------------------------------------------------ inside one resolution, one check
    /// <summary>611.3a: "as long as you control an artifact". First it begins and ends inside one resolution. Then it begins in the resolution that deals 3
    /// damage: the creature is 4/4 when state-based actions are checked (704.3) and lives. Then it ends again: a 2/2 with 3 damage dies in that check.</summary>
    [MtgTest]
    public static void Test_LayerReadMemo_AsLongAs_BeginsAndEndsInOneResolution() => AsLongAs();
    private static void AsLongAs()
    {
        var eng = Game(115001, new[] { (0, "lm_keen"), (0, "lm_secret") }, "lm_forge", "lm_flash", "lm_forge"); int keen = One(eng, "lm_keen", 0);
        Assert.Equal((2, 2), ModesTests.PT(eng, keen), "no artifact");
        ModesTests.CastM(eng, 0, "lm_forge", null); Done(eng); Assert.Equal((2, 2), ModesTests.PT(eng, keen), "the artifact came and went");
        ModesTests.CastM(eng, 0, "lm_flash", new[] { 0, 1 }); Done(eng);
        Assert.True(OnBf(eng, keen), "3 damage on a 4/4: it lives"); Assert.Equal((4, 4), ModesTests.PT(eng, keen), "with an artifact");
        ModesTests.CastM(eng, 0, "lm_forge", null); Done(eng); Assert.True(!OnBf(eng, keen), "no artifact: 3 damage on a 2/2, it dies");
        var seen = new List<string>();
        EveryState(eng, s =>
        {
            if (!s.Objects.TryGetValue(keen, out var o) || o.Zone != Zone.Battlefield) return;
            string now = $"{EffectHooks.FullPower(o, s, eng.Cards)}/{EffectHooks.FullToughness(o, s, eng.Cards)}{(EffectHooks.HasKeyword(o, Keywords.Vigilance, s, eng.Cards) ? " vigilance" : "")}";
            if (seen.LastOrDefault() != now) seen.Add(now);
        });
        Assert.Equal("2/2, 4/4 vigilance, 2/2, 4/4 vigilance, 2/2", string.Join(", ", seen), "state by state");
    }

    /// <summary>704.3: the lord and a creature its bonus kept alive. 2 damage each kills both in one check; 1 damage each kills the lord, and the next check
    /// finds a 1/1 with 1 damage.</summary>
    [MtgTest]
    public static void Test_LayerReadMemo_LordDies_WithWhatItKeptAlive() => Lord();
    private static void Lord()
    {
        foreach (int sweeps in new[] { 1, 2 })
        {
            var eng = Game(115002, new[] { (0, "lm_lord"), (0, "lm_grunt"), (0, "lm_secret"), (1, "lm_grunt") }, "lm_sweep"); int lord = One(eng, "lm_lord", 0), grunt = One(eng, "lm_grunt", 0), other = One(eng, "lm_secret", 0);
            if (sweeps == 2) eng.TestSetCounters(lord, 1); // a 2/2 lord: with 1 damage each it stays, and so does the 2/2 grunt
            Assert.Equal((2, 2), ModesTests.PT(eng, grunt), "with the lord");
            ModesTests.CastM(eng, 0, "lm_sweep", null); Done(eng);
            if (sweeps == 2)
            {
                Assert.True(OnBf(eng, lord) && OnBf(eng, grunt), "1 damage on two 2/2 creatures"); Assert.Equal((2, 8), ModesTests.PT(eng, other), "still with the lord");
                ModesTests.CastM(eng, 0, "lm_sweep", null); Done(eng);
            }
            Assert.True(!OnBf(eng, lord) && !OnBf(eng, grunt), $"sweeps {sweeps}: both are gone"); Assert.Equal((1, 7), ModesTests.PT(eng, other), "without the lord");
            var gone = eng.Log.OfType<ObjectMovedZoneEvent>().Where(m => m.OldObjectId == lord || m.OldObjectId == grunt).Where(m => m.FromZone == Zone.Battlefield).Select(m => m.OldObjectId).ToList();
            Assert.Equal(2, gone.Count, "two moves"); if (sweeps == 1) Assert.Equal(lord, gone[0], "the lord in the first check, the 1/1 with 1 damage in the next");
            EveryState(eng);
        }
    }

    /// <summary>I24: a preview on a large board, asked twice, then the real combat: the same outcome, and the views before and after the preview are the same.</summary>
    [MtgTest]
    public static void Test_LayerReadMemo_Preview_ThenTheRealCombat() => PreviewThenGame();
    private static void PreviewThenGame()
    {
        var mine = Enumerable.Repeat((0, "lm_grunt"), 12).Concat(new[] { (0, "lm_lord"), (0, "lm_lord"), (0, "lm_keen"), (0, "umezawas_jitte") }).ToArray();
        var eng = Game(115003, mine.Concat(Enumerable.Repeat((1, "lm_grunt"), 12)).Append((1, "lm_lord")).ToArray());
        int turn = eng.State.TurnNumber; LeaveForced.Until(eng, e => e.State.TurnNumber > turn && e.Pending is DeclareAttackersRequest { PlayerIndex: 0 });
        var attackers = All(eng, "lm_grunt", 0).Append(One(eng, "lm_keen", 0)).Append(All(eng, "lm_lord", 0)[0]).ToList(); var blockers = All(eng, "lm_grunt", 1);
        var p = PreviewTests.Attack(0, attackers.Select(a => (a, 1)).ToArray(), blockers.Select((b, i) => (b, attackers[i % 8 == 7 ? 13 : i])).ToArray());
        string Views() => string.Join("\n", Enumerable.Range(0, 3).Select(x => PlayerSurfaceTests.Canon(eng.ViewFor(x))));
        string before = Views(); var pv = PreviewTests.Preview(eng, 0, p);
        Assert.Equal(PlayerSurfaceTests.CanonPreview(pv), PlayerSurfaceTests.CanonPreview(PreviewTests.Preview(eng, 0, p)), "the same preview again");
        Assert.Equal(before, Views(), "the views are as before the preview"); Assert.Equal(Bypassed(Views), Views(), "and as worked out anew");
        PreviewTests.SameAsTheGame(pv, eng, PreviewTests.PlayLikePreview(eng, p), "the large board");
        Assert.True(!OnBf(eng, attackers[^1]) || pv.Creatures.Count(c => c.Dies) > 4, "creatures died"); Done(eng); EveryState(eng);
    }

    // ------------------------------------------------------------------ random games
    /// <summary>Random games with the memo and without it: every seat's view at every 9th question, and the whole log.</summary>
    [MtgTest]
    public static void Test_LayerReadMemo_Bypassed_SameViewsAndLogs()
    {
        int points = 0; string[] logs = new string[2];
        foreach (ulong seed in new ulong[] { 1, 2, 4, 9, 11, 13 })
        {
            for (int off = 0; off < 2; off++)
            {
                int step = 0, slot = off; EffectHooks.BypassReadMemo = off == 1; // set before the game: every read of the second run is worked out anew
                FuzzTests.OnGameEnd = (_, e) => logs[slot] = GameSerialization.LogToJson(e.Log.ToList());
                FuzzTests.OnStep = off == 1 ? null : (_, e) =>
                {
                    if (step++ % 9 != 0) return; points++;
                    string Views() => string.Join("\n", Enumerable.Range(0, e.State.Players.Length).Select(x => PlayerSurfaceTests.Canon(e.ViewFor(x)))) + Reads(e.State, e.Cards);
                    string kept = Views(); Assert.Equal(Bypassed(Views), kept, $"seed {seed}, event {e.Log.Count}: the views");
                };
                try { FuzzTests.RunOneManaAwareSeed(seed); } finally { FuzzTests.OnStep = null; FuzzTests.OnGameEnd = null; EffectHooks.BypassReadMemo = false; }
            }
            Assert.Equal(logs[1], logs[0], $"seed {seed}: the logs");
        }
        Assert.True(points > 100, $"not vacuous: {points}"); Console.WriteLine($"  D115: {points} questions, the same views with the memo and without");
    }

    // ------------------------------------------------------------------ the ablation
    /// <summary>Ablation: a memo that goes on answering for the next states fails each of the three scenarios.</summary>
    [MtgTest]
    public static void Test_LayerReadMemo_Ablation_KeptOverToTheNextState()
    {
        foreach (var (run, says) in new (Action, string)[] { (AsLongAs, "3 damage on a 4/4: it lives"), (Lord, "the memo and the layers agree"), (PreviewThenGame, "the views are as before the preview") })
        {
            run(); // it passes without the ablation, so what fails below is the ablation's doing
            string? said = null; EffectHooks.TestReadMemoKeptOver = true;
            try { run(); } catch (Exception e) { said = e.Message; } finally { EffectHooks.TestReadMemoKeptOver = false; }
            Assert.True(said != null && said.Contains(says), $"kept over, expected \"{says}\": {said ?? "nothing failed"}");
        }
    }

    // ------------------------------------------------------------------ what a seat may know
    /// <summary>The known definitions as they were collected before D115: from the seat's own view.</summary>
    private static HashSet<string> FromTheView(GameEngine eng, int seat)
    {
        var known = new HashSet<string>(StringComparer.Ordinal); var gc = (GameCreatedEvent)eng.Log[0]; var v = eng.ViewFor(seat);
        known.UnionWith(gc.Decklists[seat]);
        if (gc.CommandZone is { } cz && seat < cz.Count) known.UnionWith(cz[seat]);
        if (gc.Commanders is { } cm && seat < cm.Count && cm[seat] is string c1) known.Add(c1);
        if (gc.Partners is { } pt && seat < pt.Count && pt[seat] is string p1) known.Add(p1);
        known.UnionWith(v.Self.Hand.Select(c => c.DefinitionId));
        if (v.Self.LibraryTop is { } top) known.Add(top.DefinitionId);
        foreach (var x in v.Seats)
            known.UnionWith(x.Graveyard.Select(c => c.DefinitionId).Concat(x.CommandZone.Select(c => c.DefinitionId)).Concat(x.CommanderDamageTaken.Select(c => c.DefinitionId)).Concat(x.CommanderCasts.Select(c => c.DefinitionId)));
        known.UnionWith(v.Battlefield.Select(x => x.DefinitionId).Concat(v.Stack.Select(i => i.DefinitionId)).Concat(v.Exile.Select(c => c.DefinitionId)));
        if (eng.PendingFor(seat) is { } req) known.UnionWith(eng.RequestDefinitions(req));
        foreach (var id in known.ToList())
            if (eng.Cards.TryGet(id, out var d) && d != null) { if (d.AdventureId != null) known.Add(d.AdventureId); if (d.AdventureOf != null) known.Add(d.AdventureOf); if (d.PrepareId != null) known.Add(d.PrepareId); if (d.PrepareOf != null) known.Add(d.PrepareOf); }
        known.Remove(""); return known;
    }

    /// <summary>At every question of some random games, and in the four-deck game (commanders, face-down exile, a library top one may look at): the kept
    /// definitions are the view's, also when only the question has changed.</summary>
    [MtgTest]
    public static void Test_LayerReadMemo_KnownDefinitions_AreTheViews()
    {
        int points = 0, onlyTheQuestion = 0; GameState? was = null; DecisionRequest? asked = null;
        void Check(GameEngine e, string what)
        {
            if (ReferenceEquals(was, e.State) && !ReferenceEquals(asked, e.Pending)) onlyTheQuestion++;
            (was, asked) = (e.State, e.Pending); points++;
            int seat = e.Pending!.PlayerIndex; // the one seat asked, step after step: what is kept from the last question must not answer this one
            Assert.True(e.KnownDefinitions(seat).SetEquals(FromTheView(e, seat)), $"{what}, event {e.Log.Count}, seat {seat}: the known definitions");
            int next = (seat + 1) % e.State.Players.Length; Assert.True(e.KnownDefinitions(next).SetEquals(FromTheView(e, next)), $"{what}, event {e.Log.Count}, seat {next}, asked right after seat {seat}");
        }
        foreach (ulong seed in new ulong[] { 3, 5, 14, 21 })
        {
            FuzzTests.OnStep = (_, e) => Check(e, $"seed {seed}");
            try { FuzzTests.RunOneManaAwareSeed(seed); } finally { FuzzTests.OnStep = null; }
        }
        PlayerSurfaceTests.Drive((what, e) => Check(e, what), every: 5, fuzzSeeds: 0, deckSeeds: 1);
        Assert.True(points > 500 && onlyTheQuestion > 20, $"not vacuous: {points} questions, {onlyTheQuestion} with the same state as the one before");
        Console.WriteLine($"  D115: known definitions at {points} questions, {onlyTheQuestion} where only the question changed");
    }

    /// <summary>A card only an opponent's hidden cards hold: no facts; revealed on the battlefield: its facts at once; and what one seat knows never answers for another.</summary>
    [MtgTest]
    public static void Test_LayerReadMemo_CardFacts_AtOnceWhenRevealed()
    {
        var eng = Game(115004, new[] { (1, "lm_grunt"), (1, "lm_secret") }); int secret = One(eng, "lm_secret", 1);
        eng.TestMoveObject(secret, Zone.Library);
        Assert.True(eng.CardFactsFor(0, "lm_secret") == null && eng.CardFactsFor(1, "lm_secret") != null && eng.CardFactsFor(0, "lm_secret") == null, "hidden in player 1's library: its owner knows it, player 0 doesn't");
        Put(eng, 1, "lm_secret");
        Assert.Equal(7, eng.CardFactsFor(0, "lm_secret")?.Toughness ?? -1, "on the battlefield: known at once"); Assert.True(eng.CardFactsFor(2, "lm_secret") != null, "to everyone");
        Done(eng);
    }
}
