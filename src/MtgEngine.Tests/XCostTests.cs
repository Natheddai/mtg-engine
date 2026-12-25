using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.GameEngine;
using static MtgEngine.Tests.ModesTests;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>{X} costs, X as an amount and a number of targets, reveal and choose (D96; ruling ENGINE-2026-12-24-x-costs and its walkthrough). Every scenario ends
/// with ValidateState and replay equality (Done).</summary>
public static class XCostTests
{
    internal static ChooseXResponse AnyX(ChooseXRequest q, Random rng) => new(q.RequestId, q.PlayerIndex, rng.Next(q.Least, Math.Min(q.Most, 8) + 1));
    /// <summary>A legal answer to a reveal-and-choose: from one to all of the kinds, any destination.</summary>
    internal static LibraryLookResponse AnyTake(LibraryLookRequest q, Random rng)
    {
        var take = new List<int>();
        foreach (var g in q.Groups!.Value) if (g.Where(id => !take.Contains(id)).ToList() is { Count: > 0 } left && (take.Count < q.Least || rng.Next(3) > 0)) take.Add(left[rng.Next(left.Count)]);
        return new(q.RequestId, q.PlayerIndex, take.ToImmutableArray(), ImmutableArray<int>.Empty) { Destination = q.Destinations!.Value[rng.Next(q.Destinations.Value.Length)] };
    }

    // ------------------------------------------------------------------ cards
    private const string X = "{\"kind\":\"x\"}", You = "{\"of\":\"player\",\"controller\":\"you\"}", U = "\"duration\":\"untilEndOfTurn\"", Any = "{\"of\":\"any\",\"mode\":\"target\"}";
    private static string Gain(string amount) => "{\"node\":\"gainLife\",\"amount\":" + amount + ",\"target\":" + You + "}";
    private static string Spell(string id, string cost, string effect, string targets = "none", string more = "") => C(id, "Instant", more + Sp("\"targets\":\"" + targets + "\",\"effects\":[" + effect + "]"), cost);
    private static string Ab(string cost, string effect, string tap = "") => ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[" + tap + "{\"cost\":\"mana\",\"amount\":\"" + cost + "\"}],\"effects\":[" + effect + "]}]";
    private static string Less(string mana, string more = "") => ",\"abilities\":[{\"kind\":\"costModifier\",\"appliesTo\":\"spell\",\"direction\":\"reduce\",\"amount\":{\"mana\":\"" + mana + "\"},\"affected\":{\"of\":\"spell\"}" + more + "}]";
    private static string Watch(string more, string source = "") => ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"castSpell\",\"source\":{\"of\":\"spell\",\"controller\":\"you\",\"types\":[\"Instant\"]" + source + "}" + more + "},\"effects\":[" + Gain("1") + "]}]";
    internal static readonly string[] Files = { "magmaquake", "tyvars-stand", "klauths-will", "green-suns-twilight" };
    private static string FileText(string n) => File.ReadAllText(V06GridTests.RepoFile($"src/MtgEngine.Tests/data/shapes/x-{n}.json"));
    private static readonly string[] Extra =
    {
        Spell("x_only", "{X}", Gain(X)), Spell("x_twice", "{X}{X}", Gain("{\"kind\":\"x\",\"times\":2,\"plus\":1}")), Spell("x_draw", "{X}", "{\"node\":\"draw\",\"count\":" + X + ",\"target\":" + You + "}"),
        Spell("x_bolt", "{X}{R}", "{\"node\":\"damage\",\"amount\":" + X + ",\"target\":" + Any + "}", "targetAny"), Spell("x_lose", "{X}", "{\"node\":\"loseLife\",\"amount\":" + X + ",\"target\":" + You + "}"),
        Spell("x_free", "{X}{G}{G}", Gain("{\"kind\":\"x\",\"plus\":3}"), more: ",\"alternativeCost\":{\"mana\":\"{0}\",\"if\":{\"condition\":\"controlsCommander\"}}"),
        Spell("x_value", "{X}{G}", Gain("{\"kind\":\"statOf\",\"stat\":\"manaValue\",\"of\":\"source\"}")),
        C("x_gun", "Artifact", Ab("{X}", "{\"node\":\"damage\",\"amount\":" + X + ",\"target\":" + Any + "}", "{\"cost\":\"tap\"},")), C("x_cheap", "Enchantment", Less("{2}")),
        C("x_rat", "Enchantment", Less("{3}", ",\"targeting\":{\"of\":\"permanent\",\"types\":[\"Artifact\"]}")), C("x_five", "Enchantment", Watch("")), C("x_fork", "Enchantment", Watch(",\"orCopied\":true")),
        C("x_arbor", "Land Creature", ",\"power\":1,\"toughness\":1"), C("x_shy", "Creature", ",\"power\":2,\"toughness\":2,\"keywords\":[\"hexproof\"]"), C("x_shrine", "Enchantment", ""),
        C("x_dragon", "Creature", ",\"subtypes\":[\"Dragon\"],\"power\":4,\"toughness\":4,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"of\":\"permanent\",\"types\":[\"Land\"],\"controller\":\"you\"}},\"effects\":[" + Gain("1") + "]}]"),
        C("x_hydra", "Creature", ",\"power\":2,\"toughness\":2", "{X}{G}"), C("x_pain", "Creature", ",\"power\":0,\"toughness\":9,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"isDealtDamage\",\"source\":{\"self\":true}},\"effects\":[" + Gain("1") + "]}]"),
    };
    private static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.43\",\"cards\":[" + string.Join(",", cards) + "]}";
    private static CardDefinition Load(string card, string v = "0.43") => DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First();
    private static readonly Selector MvFive = Selectors.Parse(JsonDocument.Parse("{\"of\":\"spell\",\"controller\":\"you\",\"stats\":[{\"stat\":\"manaValue\",\"op\":\">=\",\"value\":5}]}").RootElement);
    private static CardDatabase? _db;
    private static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = DbM().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Files.SelectMany(f => DslLoader.LoadFromJson(FileText(f)).All).Concat(DslLoader.LoadFromJson(Doc(Extra)).All)) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        // no card loads yet that watches a spell's mana value: the selector is put on two loaded watchers by hand
        foreach (var id in new[] { "x_five", "x_fork" }) all[id] = all[id] with { Triggers = all[id].Triggers!.Select(t => t with { Source = MvFive }).ToList() };
        return _db = new CardDatabase(all.Values);
    }

    // ------------------------------------------------------------------ playing
    private static GameEngine Game(ulong seed, (int P, string Id)[] perms, params string[] spells) => BoardOn(Db(), seed, new[] { 0, 0, 0, 0 }, perms, spells.Concat(new[] { "m_bear", "m_wall" }).ToArray());
    private static GameEngine WithBoss(ulong seed, (int P, string Id)[] perms, params string[] spells)
    {
        var eng = BoardOn(Db(), seed, new[] { 0, 0, 0, 0 }, perms, spells, Enumerable.Range(0, 4).Select(p => p == 0 ? new List<string> { "m_boss" } : new List<string>()).ToList());
        eng.TestMoveObject(eng.State.Objects.Values.Single(o => o.DefinitionId == "m_boss").Id, Zone.Battlefield); return eng;
    }
    private static void Pool(GameEngine eng, int p, params (ManaColor C, int N)[] mana) { foreach (var (c, n) in mana) eng.TestFact(new ManaAddedEvent(0, p, c, n)); }
    private static int Life(GameEngine eng, int p) => eng.State.Players[p].Life;
    /// <summary>Announce the card and stop at the question for X (or whatever comes first).</summary>
    private static GameEngine Announce(GameEngine eng, string card, params (ManaColor C, int N)[] mana)
    { int h = Put(eng, 0, card, Zone.Hand); PassTo(eng, 0); Pool(eng, 0, mana); Ok(Start(eng, 0, h, -1)); return eng; }
    private static void AnswerX(GameEngine eng, int x) { var q = (ChooseXRequest)eng.Pending!; Ok(eng.SubmitDecision(new ChooseXResponse(q.RequestId, q.PlayerIndex, x))); }
    /// <summary>Cast with this X; the usual answers for the rest. The spell's stack item.</summary>
    internal static StackItem CastX(GameEngine eng, string card, int x, int[]? modes = null, params int[] targets)
    {
        int h = Put(eng, 0, card, Zone.Hand); PassTo(eng, 0); Pool(eng, 0, (ManaColor.Red, 4), (ManaColor.Green, 4), (ManaColor.Colorless, 12));
        SayX = x; Say(eng, Start(eng, 0, h, -1), modes, null, targets.Length == 0 && modes?.Contains(1) == true ? new[] { -1 } : targets);
        return eng.State.Stack.Last(i => i.Kind == StackItemKind.Spell);
    }
    private static void Without(XAblation a, Func<GameEngine> play, string what)
    {
        B1ProtectionTests.Fails(() => { var eng = play(); _ = eng; }, $"ablation {a}: {what}");
    }
    private static void Look(GameEngine eng, string to, params int[] take)
    { var q = (LibraryLookRequest)eng.Pending!; Ok(eng.SubmitDecision(new LibraryLookResponse(q.RequestId, q.PlayerIndex, take.ToImmutableArray(), ImmutableArray<int>.Empty) { Destination = to })); }
    private static bool Refused(GameEngine eng, string? to, params int[] take)
    { var q = (LibraryLookRequest)eng.Pending!; int n = eng.Log.Count; bool no = !eng.SubmitDecision(new LibraryLookResponse(q.RequestId, q.PlayerIndex, take.ToImmutableArray(), ImmutableArray<int>.Empty) { Destination = to }).Ok; return no && eng.Log.Count == n && eng.Pending == q; }
    /// <summary>Resolve until player 0 is asked which revealed cards to take.</summary>
    private static LibraryLookRequest UntilLook(GameEngine eng) { LeaveForced.Until(eng, e => e.Pending is LibraryLookRequest); return (LibraryLookRequest)eng.Pending!; }
    /// <summary>These cards on top of player 0's library, the first one on top; their ids.</summary>
    private static int[] OnTop(GameEngine eng, params string[] ids) 
    {
        var lib = eng.State.Players[0].Library.ToList(); var top = new List<int>();
        foreach (var id in ids) { int c = lib.First(x => O(eng, x).DefinitionId == id); lib.Remove(c); top.Add(c); }
        eng.TestFact(new LibraryShuffledEvent(0, 0, top.Concat(lib).ToImmutableArray(), eng.State.Rng.S)); return top.ToArray();
    }

    // ------------------------------------------------------------------ loading and text
    [MtgTest]
    public static void Test_X_Shapes_LoadPassCheckCardAndSayTheirText()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        foreach (var f in Files)
        {
            string json = FileText(f), r = CheckCard.RunJson(json);
            Assert.True(r.Contains("\"pass\"", StringComparison.Ordinal), $"{f}: {r}");
            Assert.True(oracle.Check(JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText(), "0.43").Supported, $"{f}: the oracle agrees");
            string says = Describe.Card(DslLoader.LoadFromJson(json).All.First(), DslLoader.LoadFromJson(json)); Console.WriteLine($"  {f}: {says}");
            Assert.True(!says.Contains(Describe.Marker, StringComparison.Ordinal), says);
        }
        foreach (var card in Extra.Where(c => c.Contains("{X}", StringComparison.Ordinal)))
        {
            Assert.True(oracle.Check(card, "0.43").Supported, "the oracle agrees: " + card);
            string r = CheckCard.RunJson(Doc(card)); Assert.True(r.Contains("\"pass\"", StringComparison.Ordinal), r);
        }
        Assert.Equal("You gain twice X plus one life.", Describe.Card(Load(Extra[1]), Db()).Split('\n').Last().Trim(), "twice X plus one");
    }

    /// <summary>107.3i-m: X where nothing chose one, and {X} where the engine doesn't ask, are refused by name; the oracle agrees. A v0.42 file keeps its verdict.</summary>
    [MtgTest]
    public static void Test_X_RefusedByName()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        const string Mine = "own cost has no {X}";
        foreach (var (card, says) in new[]
        {
            (Spell("x", "{G}", Gain(X)), Mine), (C("x", "Artifact", Ab("{2}", Gain(X)), "{X}"), Mine),
            (C("x", "Creature", ",\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[" + Gain(X) + "]}]", "{X}"), Mine),
            (C("x", "Creature", ",\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"ward\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{X}\"}]}]"), "{X} not implemented here"),
            (C("x", "Artifact", ",\"subtypes\":[\"Equipment\"],\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{X}\"}]}]"), "{X} not implemented here"),
            (C("x", "Enchantment", Less("{X}")), "{X} not implemented here"),
        })
        {
            var d = Load(card);
            Assert.True(!d.Supported && d.UnsupportedReason!.Contains(says, StringComparison.Ordinal), $"{says}: {d.UnsupportedReason}");
            Assert.True(!oracle.Check(card, "0.43").Supported, "the oracle refuses it too: " + says);
        }
        var old = Load(Spell("x", "{X}{G}", Gain("1")), "0.42"); Assert.True(!old.Supported && old.UnsupportedReason!.Contains("{X} in a mana cost not implemented", StringComparison.Ordinal), "v0.42: " + old.UnsupportedReason);
        Assert.True(!oracle.Check(Spell("x", "{X}{G}", Gain("1")), "0.42").Supported, "v0.42 in the oracle");
    }

    /// <summary>107.3g, 202.3e: {X} is kept by every sum of costs, counts 0 off the stack, is never "nothing to pay", and can't be paid before it is chosen.</summary>
    [MtgTest]
    public static void Test_X_CostArithmetic()
    {
        var c = ManaCost.Parse("{X}{X}{R/W}{2}", allowX: true);
        Assert.Equal("{X}{X}{2}{R/W}", c.ToString(), "text"); Assert.Equal(3, c.Total, "{X} counts 0"); Assert.True(!ManaCost.Parse("{X}", true).IsZero, "{X} is not {0}");
        Assert.Equal(2, Costs.Add(ManaCost.Zero with { Red = 1 }, c).X, "Add"); Assert.Equal(6, Costs.Times(c, 3).X, "Times"); Assert.True(c.Resolutions().All(r => r.Cost.X == 2), "hybrid halves");
        foreach (var run in new Action[] { () => ManaCost.Parse("{X}"), () => ManaPool.Empty.CanPay(ManaCost.Parse("{X}", true)) }) B1ProtectionTests.Fails(run, "never silently free");
        Assert.True(!JsonSerializer.Serialize(ManaCost.Parse("{2}{G}")).Contains("\"X\"", StringComparison.Ordinal), "old logs keep their bytes");
        Assert.Equal(1, GameEngine.ManaAllocations(new ManaPool(4, 4, 4, 4, 4, 4), ManaCost.Zero with { Generic = 12 }).Length, "above the limit, the default rule only");
        Assert.True(GameEngine.ManaAllocations(new ManaPool(1, 1, 1, 0, 0, 0), ManaCost.Zero with { Generic = 2 }).Length == 3, "a small one still lists them");
    }

    // ------------------------------------------------------------------ the question (107.3a, 601.2b)
    /// <summary>The greatest X is what can be paid; one more is refused and the question stays, nothing logged; cancel leaves no trace; {X}{X} counts twice.</summary>
    [MtgTest]
    public static void Test_X_GreatestIsPayable_OneMoreRefused_CancelLeavesNoTrace()
    {
        foreach (var (card, most, spent) in new[] { ("x_only", 7, 7), ("x_twice", 3, 6) })
        {
            var eng = Announce(Game(96001, Array.Empty<(int, string)>(), card), card, (ManaColor.Green, 7)); var q = (ChooseXRequest)eng.Pending!;
            Assert.True(q.Least == 0 && q.Most == most && q.Cancelable && q.SpellObjectId != null, $"{card}: 0 to {q.Most}");
            int n = eng.Log.Count;
            foreach (int bad in new[] { most + 1, -1 }) Assert.True(!eng.SubmitDecision(new ChooseXResponse(q.RequestId, 0, bad)).Ok && eng.Pending == q && eng.Log.Count == n, $"X = {bad} is refused");
            var fork = eng.TestFork(); Ok(fork.SubmitDecision(new CancelResponse(q.RequestId, 0)));
            Assert.True(fork.Pending is PriorityActionRequest && fork.State.Stack.IsEmpty && fork.State.Players[0].Mana.Green == 7 && !fork.Log.OfType<SpellCastEvent>().Any(e => e.DefinitionId == card), "no trace");
            AnswerX(eng, most); Say(eng, SubmitResult.Success(), null, null); var top = eng.State.Stack[^1];
            Assert.True(top.Choices!.X == most && eng.State.Players[0].Mana.Green == 7 - spent, "paid");
            var v = eng.Seat(2).View().Stack[^1]; Assert.True(v.X == most && v.ManaValue == spent && v.Description!.Contains($"X = {most}", StringComparison.Ordinal), $"every player sees X: {v}");
            int life = Life(eng, 0); Done(eng); Assert.Equal(life + (card == "x_only" ? 7 : 7), Life(eng, 0), "X life; twice 3 plus 1");
        }
    }

    /// <summary>A spell whose whole cost is {X}: X = 0 is still asked and legal, and is cast for {0}; zero of anything does nothing.</summary>
    [MtgTest]
    public static void Test_X_ZeroIsLegalAndAsked()
    {
        foreach (var card in new[] { "x_only", "x_draw", "x_lose" })
        {
            var eng = Announce(Game(96002, Array.Empty<(int, string)>(), card), card); Assert.Equal(0, ((ChooseXRequest)eng.Pending!).Most, "nothing to pay with: still asked");
            int n = eng.Log.Count, hand = eng.State.Players[0].Hand.Length; AnswerX(eng, 0); Say(eng, SubmitResult.Success(), null, null); Assert.Equal(0, eng.State.Stack[^1].Choices!.X, "X = 0"); Done(eng);
            Assert.True(!eng.Log.Skip(n).Any(e => e is LifeChangedEvent or CardDrawnEvent), card + " does nothing");
        }
    }

    /// <summary>601.2f, 118.7a: a generic reduction pays for X too; the commander tax and the reduction act on the total with X in it.</summary>
    [MtgTest]
    public static void Test_X_ReductionRaisesTheGreatestX()
    {
        var eng = Announce(Game(96003, new[] { (0, "x_cheap") }, "x_value"), "x_value", (ManaColor.Green, 3)); Assert.Equal(4, ((ChooseXRequest)eng.Pending!).Most, "{G} and two more, less {2}");
        AnswerX(eng, 4); Say(eng, SubmitResult.Success(), null, null); Assert.Equal(0, eng.State.Players[0].Mana.Total, "all three spent"); int life = Life(eng, 0); Done(eng);
        Assert.Equal(life + 5, Life(eng, 0), "its own mana value counts X, not what was paid (202.3e)");
        // a reduction that depends on the target: the best target counts for the question, the other is refused at its own
        eng = Announce(Game(96004, new[] { (0, "x_rat"), (1, "w_golem"), (1, "m_bear") }, "x_bolt"), "x_bolt", (ManaColor.Red, 2)); int golem = One(eng, "w_golem", 1), bear = One(eng, "m_bear", 1);
        Assert.Equal(4, ((ChooseXRequest)eng.Pending!).Most, "aimed at the artifact"); AnswerX(eng, 4); var t = (TargetSelectionRequest)eng.Pending!;
        Assert.True(!eng.SubmitDecision(new TargetSelectionResponse(t.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, bear)))).Ok, "the bear costs too much");
        Say(eng, SubmitResult.Success(), null, null, golem); Done(eng); Assert.True(!OnBf(eng, golem), "4 damage");
    }

    /// <summary>107.3b: cast without paying its mana cost, X is 0 and isn't asked; the printed way asks.</summary>
    [MtgTest]
    public static void Test_X_WithoutPayingItsManaCost_IsZero()
    {
        foreach (bool free in new[] { true, false })
        {
            var eng = Announce(WithBoss(96005, Array.Empty<(int, string)>(), "x_free"), "x_free", (ManaColor.Green, 4)); var q = (AlternativeCostRequest)eng.Pending!;
            Ok(eng.SubmitDecision(new AlternativeCostResponse(q.RequestId, 0, q.Options.ToList().FindIndex(o => o.Kind == (free ? "free" : "printed")))));
            if (!free) { Assert.Equal(2, ((ChooseXRequest)eng.Pending!).Most, "{G}{G} and two more"); AnswerX(eng, 2); }
            Say(eng, SubmitResult.Success(), null, null); Assert.Equal(free ? 0 : 2, eng.State.Stack[^1].Choices!.X, "X"); int life = Life(eng, 0); Done(eng); Assert.Equal(life + (free ? 3 : 5), Life(eng, 0), "X plus three");
        }
    }

    /// <summary>800.4a: a player leaves while X is asked: asked again from the live state; the asker leaves: nothing was cast.</summary>
    [MtgTest]
    public static void Test_X_LeaveWhileAsked()
    {
        foreach (int who in new[] { 1, 0 })
        {
            var eng = Announce(Game(96006, new[] { (1, "m_bear") }, "x_bolt"), "x_bolt", (ManaColor.Red, 4)); eng.LeavePlayer(who); FuzzTests.ValidateState(eng);
            Assert.True(who == 0 ? !eng.Log.OfType<SpellCastEvent>().Any(e => e.DefinitionId == "x_bolt") && eng.Pending is not ChooseXRequest : eng.Pending is ChooseXRequest { Most: 3 }, "asked again: " + eng.Pending);
            if (who == 1) { AnswerX(eng, 3); Say(eng, SubmitResult.Success(), null, null); }
            Done(eng);
        }
    }

    // ------------------------------------------------------------------ X on the stack (202.3e, 107.3g, 707.10)
    /// <summary>"Whenever you cast a spell with mana value 5 or greater" sees X; "cast or copy" sees the copy's X too. Ablations: X lost in the cast, in the copy, off the stack.</summary>
    [MtgTest]
    public static void Test_X_ManaValueOnTheStack_CastAndCopyTriggers()
    {
        GameEngine Play(int x, XAblation a = XAblation.None)
        {
            var eng = Game(96007, new[] { (0, "x_five"), (0, "x_fork") }, "x_value", "w_same"); eng.TestXAblation = a; int life = Life(eng, 0);
            var top = CastX(eng, "x_value", x); CastX(eng, "w_same", 0, null, top.StackId); Done(eng);
            Assert.Equal(life + 2 * (x + 1) + (x == 4 ? 3 : 0), Life(eng, 0), $"X = {x}: the spell and its copy, two triggers for the cast and one for the copy at 5");
            return eng;
        }
        Play(4); Play(3);
        Without(XAblation.LostInCast, () => Play(4, XAblation.LostInCast), "X lost in the cast"); Without(XAblation.CopyForgets, () => Play(4, XAblation.CopyForgets), "X lost in a copy");
        Costs.TestStackXIgnored = true; try { B1ProtectionTests.Fails(() => Play(4), "X counted 0 on the stack"); } finally { Costs.TestStackXIgnored = false; }
    }

    /// <summary>707.10: Tyvar's Stand (row 2) copied for a new target: the same +X/+X; hexproof and indestructible; ends with the turn. Its target gone: nothing.</summary>
    [MtgTest]
    public static void Test_X_TyvarsStand_CopySameX_TargetGone()
    {
        var eng = Game(96008, new[] { (0, "m_bear"), (0, "m_wall") }, "tyvars_stand", "w_choose"); int bear = One(eng, "m_bear", 0), wall = One(eng, "m_wall", 0);
        var top = CastX(eng, "tyvars_stand", 3, null, bear); TestHelpers.AutoAnswerChooseCopyTargets = false;
        try
        {
            CastX(eng, "w_choose", 0, null, top.StackId); LeaveForced.Until(eng, e => e.Pending is ChooseCopyTargetsRequest); var q = (ChooseCopyTargetsRequest)eng.Pending!;
            Assert.True(q.Count == null, "one target, as before"); Ok(eng.SubmitDecision(new ChooseCopyTargetsResponse(q.RequestId, q.PlayerIndex, ImmutableArray.Create(new Target(TargetType.Permanent, wall)))));
        }
        finally { TestHelpers.AutoAnswerChooseCopyTargets = true; }
        Done(eng); Assert.True(PT(eng, bear) == (5, 5) && PT(eng, wall) == (3, 12), $"{PT(eng, bear)} {PT(eng, wall)}");
        foreach (int c in new[] { bear, wall }) Assert.True(Has(eng, c, Keywords.Hexproof) && Has(eng, c, Keywords.Indestructible), "both keywords");
        LeaveForced.Until(eng, e => e.State.ActivePlayer == 1); Assert.True(PT(eng, bear) == (2, 2) && !Has(eng, bear, Keywords.Hexproof), "until end of turn"); Done(eng);
        eng = Game(96009, new[] { (0, "m_bear") }, "tyvars_stand"); bear = One(eng, "m_bear", 0); int sid = CastX(eng, "tyvars_stand", 2, null, bear).StackId; eng.TestMoveObject(bear, Zone.Graveyard, keepQuestion: true); Done(eng); Assert.True(Fizzled(eng, sid), "608.2b");
    }

    // ------------------------------------------------------------------ Magmaquake (row 1)
    /// <summary>Wizards 2012-07-01: it targets nothing, so hexproof doesn't matter. Each creature without flying, everyone's; X = 0 is no damage and no trigger (120.8).</summary>
    [MtgTest]
    public static void Test_X_Magmaquake_HitsHexproof_ZeroIsNoDamage()
    {
        foreach (int x in new[] { 2, 0 })
        {
            var eng = Game(96010, new[] { (0, "m_bear"), (1, "x_shy"), (1, "m_bird"), (2, "x_pain"), (1, "w_rock") }, "magmaquake"); int life = Life(eng, 2);
            int[] low = { One(eng, "m_bear", 0), One(eng, "x_shy", 1) }, stay = { One(eng, "m_bird", 1), One(eng, "x_pain", 2), One(eng, "w_rock", 1) }; int n = eng.Log.Count; CastX(eng, "magmaquake", x); Done(eng);
            Assert.True(low.All(id => OnBf(eng, id) == (x == 0)) && stay.All(id => OnBf(eng, id)), $"X = {x}"); Assert.Equal(x == 0 ? 0 : 3, eng.Log.Skip(n).OfType<DamageDealtEvent>().Count(), "damage events"); Assert.Equal(life + (x == 0 ? 0 : 1), Life(eng, 2), "the trigger");
        }
    }

    // ------------------------------------------------------------------ Klauth's Will (row 3)
    private static readonly (int, string)[] Relics = { (1, "w_rock"), (2, "x_shrine"), (3, "m_relic"), (1, "m_bear"), (1, "m_bird") };
    /// <summary>Wizards 2021-07-23, 115.6, 601.2c: modes, then X, then up to X targets, each once; X = 0 with the second mode alone is legal; both modes with no target chosen: the damage happens.</summary>
    [MtgTest]
    public static void Test_X_KlauthsWill_UpToXTargets()
    {
        var eng = WithBoss(96011, Relics, "klauths_will"); int rock = One(eng, "w_rock", 1), shrine = One(eng, "x_shrine", 2), relic = One(eng, "m_relic", 3), bear = One(eng, "m_bear", 1), bird = One(eng, "m_bird", 1);
        int h = Put(eng, 0, "klauths_will", Zone.Hand); PassTo(eng, 0); Pool(eng, 0, (ManaColor.Red, 4), (ManaColor.Green, 4)); Ok(Start(eng, 0, h, -1));
        var m = (ChooseModesRequest)eng.Pending!; Assert.Equal(2, m.Most, "a commander"); Ok(eng.SubmitDecision(new ChooseModesResponse(m.RequestId, 0, ImmutableArray.Create(0, 1))));
        Assert.Equal(5, ((ChooseXRequest)eng.Pending!).Most, "X after the modes"); AnswerX(eng, 2); var t = (TargetSelectionRequest)eng.Pending!;
        Assert.True(t.Min == 0 && t.Max == 2 && t.Mode == 1 && t.Options.Length == 3, $"up to 2 of 3: {t}"); Target T(int id) => new(TargetType.Permanent, id);
        foreach (var bad in new[] { new[] { rock, shrine, relic }, new[] { rock, rock }, new[] { bear } }) Assert.True(!eng.SubmitDecision(new TargetSelectionResponse(t.RequestId, 0, bad.Select(T).ToImmutableArray())).Ok && eng.Pending == t, "refused: " + string.Join(",", bad));
        Say(eng, SubmitResult.Success(), null, null, relic, shrine); Done(eng);
        Assert.True(OnBf(eng, rock) && !OnBf(eng, shrine) && !OnBf(eng, relic) && !OnBf(eng, bear) && OnBf(eng, bird), "both modes with X = 2");
        // X = 0 with the second mode alone, and with nothing at all to destroy
        foreach (bool relics in new[] { true, false })
        {
            eng = Game(96012, relics ? Relics : Array.Empty<(int, string)>(), "klauths_will"); int sid = CastX(eng, "klauths_will", relics ? 0 : 3, new[] { 1 }).StackId; Assert.True(eng.State.Stack[^1].Targets.IsEmpty, "no targets"); Done(eng);
            Assert.True(!Fizzled(eng, sid) && (!relics || OnBf(eng, One(eng, "w_rock", 1))), "legal, and does nothing");
        }
        eng = WithBoss(96013, Relics, "klauths_will"); bear = One(eng, "m_bear", 1); rock = One(eng, "w_rock", 1); CastX(eng, "klauths_will", 3, new[] { 0, 1 }); Done(eng); Assert.True(!OnBf(eng, bear) && OnBf(eng, rock), "no target chosen: the damage happens");
    }

    /// <summary>608.2b (reading 1 of the modes ruling): every chosen target gone: nothing happens, the damage included; one of two gone: the rest works.</summary>
    [MtgTest]
    public static void Test_X_KlauthsWill_TargetsGone()
    {
        foreach (bool all in new[] { true, false })
        {
            var eng = WithBoss(96014, Relics, "klauths_will"); int rock = One(eng, "w_rock", 1), shrine = One(eng, "x_shrine", 2), bear = One(eng, "m_bear", 1); int sid = CastX(eng, "klauths_will", 2, new[] { 0, 1 }, rock, shrine).StackId;
            eng.TestMoveObject(rock, Zone.Exile, keepQuestion: true); if (all) eng.TestMoveObject(shrine, Zone.Exile, keepQuestion: true); Done(eng);
            Assert.True(Fizzled(eng, sid) == all && OnBf(eng, bear) == all && !OnBf(eng, shrine), $"all gone: {all}");
        }
    }

    /// <summary>601.2c, 707.10c: X = 3 with two targets, copied: two new targets are asked for, never three; the copy has the same X. With none, nothing is asked.</summary>
    [MtgTest]
    public static void Test_X_KlauthsWill_CopyHasAsManyTargets()
    {
        var eng = WithBoss(96015, Relics.Concat(new[] { (2, "w_golem") }).ToArray(), "klauths_will", "w_choose"); int rock = One(eng, "w_rock", 1), shrine = One(eng, "x_shrine", 2), relic = One(eng, "m_relic", 3), golem = One(eng, "w_golem", 2);
        var top = CastX(eng, "klauths_will", 3, new[] { 1 }, rock, shrine); TestHelpers.AutoAnswerChooseCopyTargets = false;
        try
        {
            CastX(eng, "w_choose", 0, null, top.StackId); LeaveForced.Until(eng, e => e.Pending is ChooseCopyTargetsRequest); var q = (ChooseCopyTargetsRequest)eng.Pending!; Assert.True(q.Count == 2 && q.Mode == 1, $"two: {q}");
            SubmitResult Answer(params int[] ids) => eng.SubmitDecision(new ChooseCopyTargetsResponse(q.RequestId, 0, ids.Select(i => new Target(TargetType.Permanent, i)).ToImmutableArray()));
            Assert.True(!Answer(relic).Ok && !Answer(relic, golem, rock).Ok && !Answer(relic, relic).Ok, "one, three or the same twice are refused"); Ok(Answer(relic, golem));
            var copy = eng.State.Stack[^1]; Assert.True(copy.Choices!.X == 3 && copy.Targets.Length == 2, "the same X");
        }
        finally { TestHelpers.AutoAnswerChooseCopyTargets = true; }
        Done(eng); Assert.True(new[] { rock, shrine, relic, golem }.All(id => !OnBf(eng, id)), "four destroyed");
        eng = WithBoss(96016, Relics, "klauths_will", "w_choose"); top = CastX(eng, "klauths_will", 2, new[] { 0, 1 }); TestHelpers.AutoAnswerChooseCopyTargets = false;
        try { CastX(eng, "w_choose", 0, null, top.StackId); LeaveForced.Until(eng, e => e.Pending is ChooseCopyTargetsRequest || e.State.Stack.IsEmpty); Assert.True(eng.Pending is not ChooseCopyTargetsRequest, "nothing to choose"); }
        finally { TestHelpers.AutoAnswerChooseCopyTargets = true; }
        Done(eng);
    }

    // ------------------------------------------------------------------ Green Sun's Twilight (row 4)
    /// <summary>Wizards 2023-02-04: X is 5 or more, a creature and a land chosen: both to hand, or both onto the battlefield; one of each can't be answered. They enter together, under your
    /// control, and the land isn't a land play (305.4). X = 5 is the announced X, also with fewer than six cards. Ablation: moved one by one.</summary>
    [MtgTest]
    public static void Test_X_GreenSunsTwilight_FiveOrMore_BothTogether()
    {
        foreach (string to in new[] { "hand", "battlefield" }) Play(to);
        Without(XAblation.OneByOne, () => Play("battlefield", XAblation.OneByOne), "the land entered alone, before the Dragon");
        GameEngine Play(string to, XAblation a = XAblation.None)
        {
            var eng = Game(96017, Array.Empty<(int, string)>(), "green_suns_twilight", "x_dragon", "x_only", "x_draw", "x_lose"); var top = OnTop(eng, "x_only", "x_dragon", "plateau", "x_draw", "m_bear", "x_lose"); int life = Life(eng, 0);
            eng.TestXAblation = a; CastX(eng, "green_suns_twilight", 5); int n = eng.Log.Count; var q = UntilLook(eng);
            Assert.True(q.Cards.SequenceEqual(top) && q.Least == 1 && q.Destinations!.Value.SequenceEqual(new[] { "hand", "battlefield" }) && q.Eligible.Length == 3, $"six cards: {q}");
            Assert.True(eng.Log.Skip(n).OfType<CardsRevealedEvent>().Single().CardIds.SequenceEqual(top), "all of them revealed");
            foreach (int seat in new[] { 0, 1, 3 }) Assert.True(eng.Seat(seat).View().Revealed!.Value.Select(c => c.ObjectId).SequenceEqual(top), "to every player");
            Assert.True(Refused(eng, to) && Refused(eng, "graveyard", top[1]) && Refused(eng, to, top[1], top[4]) && Refused(eng, to, top[0]) && Refused(eng, to, top[2], top[2]), "nothing, another zone, two creatures, neither kind, the same twice");
            int plays = eng.State.Players[0].LandsPlayedThisTurn; Look(eng, to, top[2], top[1]); var after = eng.Log.Skip(n).OfType<ObjectMovedZoneEvent>().Where(e => top.Contains(e.OldObjectId)).ToList();
            Assert.True(after.Count == 2 && after.All(e => e.NewObject.Zone == (to == "hand" ? Zone.Hand : Zone.Battlefield) && e.NewObject.ControllerIndex == 0), "both to the same place"); Assert.True(eng.Seat(1).View().Revealed == null, "no longer shown");
            Assert.Equal(plays, eng.State.Players[0].LandsPlayedThisTurn, "not a land play"); Assert.True(eng.Log.OfType<LibraryBottomedEvent>().Last().Bottom.Length == 4 && eng.State.Players[0].Library.TakeLast(4).ToHashSet().SetEquals(new[] { top[0], top[3], top[4], top[5] }), "the rest at the bottom");
            Done(eng); Assert.Equal(life + (to == "hand" ? 0 : 1), Life(eng, 0), "the Dragon saw the land that entered with it (603.6a)");
            return eng;
        }
        // the library holds three cards: X is still 5
        var few = Game(96018, Array.Empty<(int, string)>(), "green_suns_twilight"); CastX(few, "green_suns_twilight", 5); var two = OnTop(few, "m_bear"); foreach (int id in few.State.Players[0].Library.Skip(3).ToList()) few.TestMoveObject(id, Zone.Exile, keepQuestion: true);
        var fq = UntilLook(few); Assert.True(fq.Cards.Length == 3 && fq.Destinations!.Value.Length == 2, "three cards, both places"); Look(few, "battlefield", two); Done(few); Assert.Equal(1, All(few, "m_bear", 0).Count, "entered");
    }

    /// <summary>X = 4: hand only. The user's readings, 2026-12-24: at least one card must be taken when one can be; a card that is both a land and a creature fills one place, and
    /// another land may be taken too. No creature or land: all go to the bottom, nothing is asked.</summary>
    [MtgTest]
    public static void Test_X_GreenSunsTwilight_HandOnly_MustTake_BothTypes()
    {
        var eng = Game(96019, Array.Empty<(int, string)>(), "green_suns_twilight", "x_arbor", "x_only"); var top = OnTop(eng, "x_arbor", "plateau", "x_only", "x_arbor", "x_only"); CastX(eng, "green_suns_twilight", 4); var q = UntilLook(eng);
        Assert.True(q.Cards.Length == 5 && q.Destinations!.Value.SequenceEqual(new[] { "hand" }) && q.MaxTake == 2, "hand only"); Assert.True(Refused(eng, "battlefield", top[0]) && Refused(eng, null) && Refused(eng, null, top[0], top[1], top[3]), "not the battlefield, not nothing, not three");
        var both = eng.TestFork(); Look(eng, "hand", top[1], top[0]); Assert.Equal(2, eng.Log.OfType<ObjectMovedZoneEvent>().Count(e => top.Contains(e.OldObjectId) && e.NewObject.Zone == Zone.Hand), "a land, and the land creature as the creature"); Done(eng);
        Look(both, "hand", top[0], top[3]); Done(both); // two of them: one as the creature, one as the land
        eng = Game(96020, Array.Empty<(int, string)>(), "green_suns_twilight", "x_only"); top = OnTop(eng, "x_only", "x_only", "x_only"); CastX(eng, "green_suns_twilight", 2); LeaveForced.Until(eng, e => e.Pending is LibraryLookRequest || e.State.Stack.IsEmpty);
        Assert.True(eng.Pending is not LibraryLookRequest && eng.Log.OfType<LibraryBottomedEvent>().Last().Bottom.ToHashSet().SetEquals(top), "all three to the bottom"); Done(eng);
    }

    /// <summary>903.8, 107.3g: a commander with {X} and no use for it: X is asked, the tax and X add up, and on the battlefield its {X} counts 0.</summary>
    [MtgTest]
    public static void Test_X_CommanderTax_PermanentCountsZero()
    {
        var eng = BoardOn(Db(), 96023, new[] { 0, 0, 0, 0 }, new[] { (0, "x_cheap") }, new[] { "m_bear" }, Enumerable.Range(0, 4).Select(p => p == 0 ? new List<string> { "x_hydra" } : new List<string>()).ToList());
        int Hydra() => eng.State.Objects.Values.Single(o => o.DefinitionId == "x_hydra").Id;
        foreach (int most in new[] { 7, 5 }) // {G} and 5, less {2}; then the tax of {2}
        {
            PassTo(eng, 0); Pool(eng, 0, (ManaColor.Green, 6)); Ok(Start(eng, 0, Hydra(), -1)); Assert.Equal(most, ((ChooseXRequest)eng.Pending!).Most, "the greatest X"); AnswerX(eng, most); Say(eng, SubmitResult.Success(), null, null);
            Assert.True(eng.State.Players[0].Mana.Total == 0 && Costs.ManaValueOnStack(Db().Get("x_hydra"), eng.State.Stack[^1].Choices!.X) == most + 1, "paid"); LeaveForced.Until(eng, e => e.State.Stack.IsEmpty);
            Assert.True(OnBf(eng, Hydra()) && Amounts.ManaValue(O(eng, Hydra()), eng.State, eng.Cards) == 1, "mana value 1 on the battlefield"); eng.TestMoveObject(Hydra(), Zone.Command);
        }
        Done(eng);
    }

    // ------------------------------------------------------------------ a player leaves at each new question (LeaveForced)
    /// <summary>701.20a: while the choice is open every seat sees the revealed cards and nothing else of the library; no other hidden card changes a view.</summary>
    [MtgTest]
    public static void Test_X_RevealedCardsArePublic_NothingElseIs()
    {
        var eng = LeaveSetupReveal(); var shown = PlayerSurfaceTests.RevealedIds(eng);
        for (int seat = 0; seat < eng.State.Players.Length; seat++)
        {
            var v = eng.ViewFor(seat); Assert.True(shown.Length == 6 && v.Revealed!.Value.Select(r => r.ObjectId).SequenceEqual(shown), "the six revealed cards");
            for (int n = 0; n < 5; n++) Assert.Equal(PlayerSurfaceTests.Canon(v), PlayerSurfaceTests.Canon(eng.TestFork(PlayerSurfaceTests.Permute(eng.State, seat, new Random(n), shown)).ViewFor(seat)), "the hidden cards changed places");
        }
    }

    internal static GameEngine LeaveSetupX() => Announce(Game(96030, new[] { (1, "m_bear"), (2, "m_bear") }, "x_bolt"), "x_bolt", (ManaColor.Red, 4));
    internal static GameEngine LeaveSetupAbilityX() { var e = Game(96031, new[] { (0, "x_gun"), (1, "m_bear") }); PassTo(e, 0); Pool(e, 0, (ManaColor.Red, 4)); Ok(Start(e, 0, One(e, "x_gun", 0), 0)); return e; }
    internal static GameEngine LeaveSetupReveal() { var e = Game(96032, new[] { (1, "m_bear") }, "green_suns_twilight"); OnTop(e, "m_bear", "plateau"); CastX(e, "green_suns_twilight", 5); UntilLook(e); return e; }
    internal static GameEngine LeaveSetupUpTo()
    { var e = Announce(Game(96033, Relics, "klauths_will"), "klauths_will", (ManaColor.Red, 4), (ManaColor.Green, 2)); var m = (ChooseModesRequest)e.Pending!; Ok(e.SubmitDecision(new ChooseModesResponse(m.RequestId, 0, ImmutableArray.Create(1)))); AnswerX(e, 3); return e; }
    internal static GameEngine LeaveSetupCopy()
    {
        var e = Game(96034, Relics, "klauths_will", "w_choose"); var top = CastX(e, "klauths_will", 2, new[] { 1 }, One(e, "w_rock", 1), One(e, "x_shrine", 2)); TestHelpers.AutoAnswerChooseCopyTargets = false;
        try { CastX(e, "w_choose", 0, null, top.StackId); LeaveForced.Until(e, x => x.Pending is ChooseCopyTargetsRequest); } finally { TestHelpers.AutoAnswerChooseCopyTargets = true; }
        return e;
    }

    // ------------------------------------------------------------------ activated abilities (602.2b, 107.3a)
    /// <summary>{X} in an activation cost: asked before the target, on the item, the same for a copy of the board state after the source left; the ability is never a free mana source.</summary>
    [MtgTest]
    public static void Test_X_ActivationCost()
    {
        foreach (bool gone in new[] { false, true })
        {
            var eng = Game(96021, new[] { (0, "x_gun"), (1, "m_wall") }); int gun = One(eng, "x_gun", 0), wall = One(eng, "m_wall", 1); PassTo(eng, 0); Pool(eng, 0, (ManaColor.Red, 5));
            Ok(Start(eng, 0, gun, 0)); var q = (ChooseXRequest)eng.Pending!; Assert.True(q.Most == 5 && q.SpellObjectId == null && q.AbilityIndex == 0, $"{q}"); Assert.True(!eng.SubmitDecision(new ChooseXResponse(q.RequestId, 0, 6)).Ok, "6 is too much");
            var fork = eng.TestFork(); Ok(fork.SubmitDecision(new CancelResponse(q.RequestId, 0))); Assert.True(!O(fork, gun).Tapped && fork.State.Players[0].Mana.Red == 5, "cancel leaves no trace");
            AnswerX(eng, 4); Say(eng, SubmitResult.Success(), null, null, wall); Assert.True(eng.State.Stack[^1].Choices!.X == 4 && eng.State.Players[0].Mana.Red == 1, "paid 4"); Assert.True(eng.Seat(1).View().Stack[^1].Description!.EndsWith("X = 4.", StringComparison.Ordinal), "seen");
            if (gone) eng.TestMoveObject(gun, Zone.Graveyard, keepQuestion: true); int n = eng.Log.Count; LeaveForced.Until(eng, e => e.State.Stack.IsEmpty); Assert.Equal(4, eng.Log.Skip(n).OfType<DamageDealtEvent>().Single().Amount, "X damage"); Done(eng);
        }
    }

    /// <summary>601.2g, 616.1: X paid with Treasures whose sacrifice waits on an order of replacements: the same X after the pause.</summary>
    [MtgTest]
    public static void Test_X_PaidWithTreasure_SacrificePauses_SameX()
    {
        var eng = Game(96022, new[] { (0, "w_void"), (0, "w_void2") }, "x_only", "w_hoard"); CastX(eng, "w_hoard", 0); LeaveForced.Until(eng, e => e.State.Stack.IsEmpty); int h = Put(eng, 0, "x_only", Zone.Hand); LeaveForced.Until(eng, e => e.State.ActivePlayer == 1); PassTo(eng, 0);
        Ok(Start(eng, 0, h, -1)); Assert.Equal(1, ((ChooseXRequest)eng.Pending!).Most, "one Treasure"); AnswerX(eng, 1); bool paused = false;
        for (int i = 0; i < 12 && !eng.State.Stack.Any(s => s.DefinitionId == "x_only"); i++)
            if (eng.Pending is ReplacementOrderRequest) { paused = true; TestHelpers.AutoHandleNonPriority(eng); } else if (eng.Pending is ManaSourcesRequest ms) Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, ms.Suggested))); else if (eng.Pending is ManaPaymentRequest mp) Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null))); else TestHelpers.AutoHandleNonPriority(eng);
        Assert.True(paused && eng.State.Stack[^1].Choices!.X == 1, $"paused {paused}"); int life = Life(eng, 0); Done(eng); Assert.Equal(life + 1, Life(eng, 0), "X = 1");
    }

    /// <summary>601.2c, 800.4a: "up to X target ..." as a whole spell; the player with every legal target leaves while they are asked: the cast goes on without targets.</summary>
    [MtgTest]
    public static void Test_X_UpTo_EveryTargetLeaves_CastGoesOn()
    {
        string card = Spell("p_smash", "{X}{R}", "{\"node\":\"destroy\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"anyTypes\":[\"Artifact\",\"Enchantment\"],\"quantity\":{\"kind\":\"upTo\",\"n\":" + X + "}}}", "targetArtifactOrEnchantment");
        var all = Db().All.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase); foreach (var x in DslLoader.LoadFromJson(Doc(card)).All) all[x.Id] = x;
        var eng = BoardOn(new CardDatabase(all.Values), 5400, new[] { 0, 0, 0, 0 }, new[] { (1, "w_rock"), (1, "m_relic") }, new[] { "p_smash" }); Announce(eng, "p_smash", (ManaColor.Red, 4)); AnswerX(eng, 2);
        Assert.True(eng.Pending is TargetSelectionRequest { Min: 0, Max: 2 }, "up to two"); eng.LeavePlayer(1); FuzzTests.ValidateState(eng);
        Assert.True(eng.Pending is TargetSelectionRequest { Max: 0 } q && q.Options.IsEmpty, "still asked, nothing to choose: " + eng.Pending);
        Ok(eng.SubmitDecision(new TargetSelectionResponse(eng.Pending!.RequestId, 0, ImmutableArray<Target>.Empty))); Say(eng, SubmitResult.Success(), null, null);
        Assert.True(eng.State.Stack[^1].Choices!.X == 2 && eng.State.Stack[^1].Targets.IsEmpty, "cast with X = 2 and no targets"); Done(eng);
    }

    /// <summary>107.3a, 800.4a: a cost increase leaves with its controller while X is asked: the greatest X is worked out again, for a spell and for an ability.</summary>
    [MtgTest]
    public static void Test_X_TaxLeaves_GreatestXAskedAgain()
    {
        string Tax(string id, string to) => C(id, "Enchantment", ",\"abilities\":[{\"kind\":\"costModifier\",\"appliesTo\":\"" + to + "\",\"direction\":\"increase\",\"amount\":{\"mana\":\"{2}\"},\"affected\":" + (to == "spell" ? "{\"of\":\"spell\"}" : "{\"of\":\"permanent\"}") + "}]");
        var all = Db().All.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase); foreach (var x in DslLoader.LoadFromJson(Doc(Tax("p_tax", "spell"), Tax("p_tax2", "activated"))).All) { Assert.True(x.Supported, x.UnsupportedReason ?? ""); all[x.Id] = x; }
        foreach (bool spell in new[] { true, false })
        {
            var eng = BoardOn(new CardDatabase(all.Values), 5402, new[] { 0, 0, 0, 0 }, new[] { (1, spell ? "p_tax" : "p_tax2"), (0, "x_gun"), (2, "m_wall") }, new[] { "x_only" });
            if (spell) Announce(eng, "x_only", (ManaColor.Red, 5)); else { PassTo(eng, 0); Pool(eng, 0, (ManaColor.Red, 5)); Ok(Start(eng, 0, One(eng, "x_gun", 0), 0)); }
            Assert.Equal(3, ((ChooseXRequest)eng.Pending!).Most, "five less the tax of two"); eng.LeavePlayer(1); FuzzTests.ValidateState(eng); Assert.Equal(5, ((ChooseXRequest)eng.Pending!).Most, "the tax left");
            AnswerX(eng, 5); Say(eng, SubmitResult.Success(), null, null); Assert.Equal(0, eng.State.Players[0].Mana.Total, "paid"); Done(eng);
        }
    }

    /// <summary>605.1a, D96: a mana ability with {X} in its cost is never planned as a free source: with nothing else, a spell that needs its mana isn't on offer.</summary>
    [MtgTest]
    public static void Test_X_ManaAbilityWithX_IsNotAFreeSource()
    {
        string rock = C("p_xrock", "Artifact", Ab("{X}", "{\"node\":\"addMana\",\"color\":\"C\",\"amount\":1,\"target\":" + You + "}", "{\"cost\":\"tap\"},"));
        var all = Db().All.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase); foreach (var x in DslLoader.LoadFromJson(Doc(rock)).All) { Assert.True(x.Supported, x.UnsupportedReason ?? ""); all[x.Id] = x; }
        var eng = BoardOn(new CardDatabase(all.Values), 5403, new[] { 0, 0, 0, 0 }, new[] { (0, "p_xrock") }, new[] { "x_only" }); Announce(eng, "x_only"); Assert.Equal(0, ((ChooseXRequest)eng.Pending!).Most, "its mana is made by hand, first");
        Ok(eng.SubmitDecision(new CancelResponse(eng.Pending!.RequestId, 0))); int r = One(eng, "p_xrock", 0); Ok(Start(eng, 0, r, 0)); AnswerX(eng, 0); Say(eng, SubmitResult.Success(), null, null); Assert.True(eng.State.Players[0].Mana.Colorless == 1 && O(eng, r).Tapped, "used by hand: one mana"); Done(eng);
    }

    /// <summary>107.3i-k: a token made by an {X} spell has abilities of its own: X in them is not the spell's X, so the card is refused by name.</summary>
    [MtgTest]
    public static void Test_X_TokenAbilityWithX_RefusedByName()
    {
        string card = Spell("p_tok", "{X}{G}", "{\"node\":\"createToken\",\"count\":" + X + ",\"name\":\"Soldier\",\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"],\"colors\":[\"W\"],\"power\":1,\"toughness\":1,\"target\":" + You + ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":{\"self\":true}},\"effects\":[" + Gain("%") + "]}]}");
        Assert.True(Load(card.Replace("%", "1")).Supported, "with a plain number it loads: " + Load(card.Replace("%", "1")).UnsupportedReason);
        var d = Load(card.Replace("%", X)); Assert.True(!d.Supported && d.UnsupportedReason!.Contains("own cost has no {X}", StringComparison.Ordinal), "refused: " + d.UnsupportedReason);
    }

    /// <summary>The card's own text says X: two wordings that say "a" or "1" (check-card reads the text beside the card).</summary>
    [MtgTest]
    public static void Test_X_TextSaysX_CountersAndScry()
    {
        foreach (var (effect, targets) in new[] { ("{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":" + X + ",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}", "targetCreature"), ("{\"node\":\"scry\",\"count\":" + X + ",\"target\":" + You + "}", "none") })
        {
            string card = Spell("p_text", "{X}{U}", effect, targets), says = Describe.Card(Load(card), Db()).Split('\n').Last();
            Assert.True(System.Text.RegularExpressions.Regex.IsMatch(says, "\\bX\\b"), says); Assert.True(CheckCard.RunJson(Doc(card)).Contains("\"pass\"", StringComparison.Ordinal), "check-card: " + says);
        }
    }
}
