using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>Token copies made by an ability (707.2, 111.1), "at the beginning of combat" (507.1), a delayed "sacrifice it" (603.7) and "the legend rule doesn't apply to" (704.5j), D104: Helm of the
/// Host and Cadric, Soul Kindler from data/shapes/copytoken-*.json; Embercleave, Mithril Coat and Bofur as compiled (data/copytoken-originals.json); the "z_" cards are made up. Every scenario
/// ends with ValidateState and replay (Done). [wotc] = a Wizards ruling with its date.</summary>
public static class CopyTokenTests
{
    internal static readonly string[] Files = { "copytoken-helm-of-the-host", "copytoken-cadric" };
    private const string Helm = "helm_of_the_host", Cadric = "cadric_soul_kindler", King = "z_king", Legend = ",\"supertypes\":[\"Legendary\"]", Depala = PayXTests.Depala, Konda = "kondas_banner";
    private static string C(string id, string types, string cost, string more) => PayXTests.C(id, types, cost, more);
    private static string Body(string subtypes, int p, int t, string more = "") => PayXTests.Body(subtypes, p, t, more);
    private static string Combat(string copy, string who = "\"controller\":\"you\",") => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"beginningOfCombat\",\"source\":{" + who + "\"of\":\"any\"}},\"effects\":[{\"node\":\"copyPermanent\"," + copy + "}]}";
    private const string Host = "\"target\":{\"of\":\"permanent\",\"relation\":\"host\"}", This = "\"target\":{\"self\":true}", Equip1 = "{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}";
    private static string OnEntry(string instead) => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"duration\":\"indefinite\",\"instead\":" + instead + "}";
    private const string Off = "{\"kind\":\"static\",\"static\":\"noLegendRule\",\"duration\":\"whileSourceRemains\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\"}}";
    private static readonly string[] Extra =
    {
        C(King, "Creature", "{W}", Legend + Body("Dwarf", 2, 2)),
        C("z_mirror", "Artifact", "{1}", ",\"subtypes\":[\"Equipment\"],\"abilities\":[" + Combat(Host) + "," + Equip1 + "]"), // Helm without the two sentences about the token
        C("z_echo", "Creature", "{1}", Body("Golem", 1, 1, ",\"abilities\":[" + Combat(This + ",\"atNextEndStep\":\"exile\"") + "]")),
        C("z_each", "Creature", "{1}", Body("Golem", 1, 1, ",\"abilities\":[" + Combat(This + ",\"gains\":[\"haste\",\"trample\"]", "") + "]")),
        C("z_clone", "Creature", "{1}", Body("Shapeshifter", 0, 0, ",\"abilities\":[" + OnEntry("{\"node\":\"enterAsCopy\",\"of\":{\"types\":[\"Creature\"]},\"optional\":true}") + "]")),
        C("z_herald", "Creature", "{1}", Legend + Body("Dwarf", 1, 1, ",\"abilities\":[" + OnEntry("{\"node\":\"enterWithCounters\",\"kind\":\"p1p1\",\"amount\":1}")
            + ",{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"gainLife\",\"amount\":3,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]")),
        C("z_slow", "Creature", "{1}", Legend + Body("Ogre", 1, 1, ",\"abilities\":[" + OnEntry("{\"node\":\"enterTapped\"}") + "]")),
        C("z_box", "Enchantment", "{1}", ",\"abilities\":[" + Off + "]"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = BannerTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Files.Append(PayXTests.File).Append("b4-card-genji-glove").Select(AuraTests.Shape).Append(File.ReadAllText(V06GridTests.RepoFile("src/MtgEngine.Tests/data/copytoken-originals.json")))
                     .Append("{\"schemaVersion\":\"0.45\",\"cards\":[" + string.Join(",", Extra) + "]}").SelectMany(j => DslLoader.LoadFromJson(j).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }
    private static GameEngine Game(ulong seed, (int P, string Id)[] perms, params string[] spells) => BoardOn(Db(), seed, new[] { 6, 0 }, perms, spells);

    // ------------------------------------------------------------------ playing and reading
    private static void Attach(GameEngine eng, int what, int to) => eng.TestFact(new AttachedEvent(0, what, null, new Target(TargetType.Permanent, to), "test", null));
    private static List<int> Tokens(GameEngine eng, int p = 0) => eng.State.Battlefield.Where(x => O(eng, x).IsToken && EffectHooks.DerivedController(O(eng, x), eng.State, eng.Cards) == p).ToList();
    private static CardDefinition Def(GameEngine eng, int id) => EffectHooks.TryEffectiveDef(O(eng, id), eng.State, eng.Cards, out var d) ? d! : throw new Exception("no definition");
    private static bool Has(GameEngine eng, int id, string kw) => EffectHooks.HasKeyword(O(eng, id), kw, eng.State, eng.Cards);
    /// <summary>"name power/toughness [legendary] [haste]".</summary>
    private static string Look(GameEngine eng, int id)
        => $"{Def(eng, id).Id} {EffectHooks.FullPower(O(eng, id), eng.State, eng.Cards)}/{EffectHooks.FullToughness(O(eng, id), eng.State, eng.Cards)}{(Def(eng, id).IsLegendary ? " legendary" : "")}{(Has(eng, id, Keywords.Haste) ? " haste" : "")}";
    private static string Looks(GameEngine eng, int p = 0) => string.Join("; ", Tokens(eng, p).Select(t => Look(eng, t)));
    /// <summary>Player 0's combat has begun and the ability is on the stack, with player 0 to act.</summary>
    private static void Waiting(GameEngine eng, string source = Helm) => LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest { PlayerIndex: 0 } && e.State.Stack.Any(i => i.DefinitionId == source));
    private static void Resolve(GameEngine eng) => LeaveForced.Until(eng, e => e.State.Stack.IsEmpty && e.State.QueuedTriggers.IsEmpty && e.Pending is PriorityActionRequest or DeclareAttackersRequest);
    private static void At(GameEngine eng, TurnStep step, int turn = 0) => LeaveForced.Until(eng, e => e.State.Step == step && (turn == 0 || e.State.TurnNumber == turn) && e.State.Stack.IsEmpty && e.State.QueuedTriggers.IsEmpty && e.Pending is PriorityActionRequest);
    private static void Steal(GameEngine eng, int id, int by) => eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, id, O(eng, id).DefinitionId, "setController", 0, 0, "", "indefinite", null, false, seq, Origin: "resolution",
        AffectedIds: ImmutableArray.Create(id), ControllerPlayer: by, CreatedTurn: eng.State.TurnNumber));
    private static int EnterAs(GameEngine eng, int p, int copied)
    {
        TestHelpers.AutoAnswerEntryChoice = false;
        try
        {
            var had = eng.State.Battlefield.ToHashSet(); int h = Put(eng, p, "z_clone", Zone.Hand); eng.TestMoveObject(h, Zone.Battlefield);
            var q = (EntryChoiceRequest)eng.Pending!; Ok(eng.SubmitDecision(new EntryChoiceResponse(q.RequestId, q.PlayerIndex, copied.ToString()))); return eng.State.Battlefield.Where(x => !had.Contains(x)).DefaultIfEmpty(-1).First(); // -1: the legend rule has taken it
        }
        finally { TestHelpers.AutoAnswerEntryChoice = true; }
    }
    /// <summary>Passes until Cadric's controller is asked "you may pay {1}", without answering.</summary>
    private static OptionalEffectRequest Asked(GameEngine eng)
    {
        var was = TestHelpers.AutoOptionalUse; TestHelpers.AutoOptionalUse = null;
        try { LeaveForced.Until(eng, e => e.Pending is OptionalEffectRequest); } finally { TestHelpers.AutoOptionalUse = was; }
        return (OptionalEffectRequest)eng.Pending!;
    }
    internal static void Pay(GameEngine eng, bool yes = true)
    {
        var q = Asked(eng); Ok(eng.SubmitDecision(new OptionalEffectResponse(q.RequestId, q.PlayerIndex, yes)));
        if (eng.Pending is ManaSourcesRequest ms) Ok(eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, ms.PlayerIndex, ms.Suggested)));
        if (eng.Pending is AbilityManaPaymentRequest mp) Ok(eng.SubmitDecision(new AbilityManaPaymentResponse(mp.RequestId, mp.PlayerIndex, 0)));
    }
    private static void With(GameEngine.CopyTokenAblation a, Action run) { GameEngine.TestCopyTokenAblation = a; try { run(); } finally { GameEngine.TestCopyTokenAblation = 0; } }

    // ------------------------------------------------------------------ loading and text
    [MtgTest]
    public static void Test_CopyToken_Shapes_LoadPassCheckCardAndSayTheirText()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        foreach (var f in Files)
        {
            string json = AuraTests.Shape(f), r = CheckCard.RunJson(json); Assert.True(r.Contains("\"pass\"", StringComparison.Ordinal) && !r.Contains("not driven", StringComparison.Ordinal), $"{f}: {r}");
            string card = JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetRawText();
            Assert.True(oracle.Check(card, "0.45").Supported && !oracle.Check(card, "0.44").Supported && !DslLoader.LoadFromJson(json.Replace("\"0.45\"", "\"0.44\"")).All.First().Supported, $"{f}: from v0.45");
            string says = Describe.Card(DslLoader.LoadFromJson(json).All.First(), DslLoader.LoadFromJson(json));
            foreach (var part in f == Files[0] ? new[] { "At the beginning of combat on your turn, create a token that's a copy of equipped creature, except the token isn't legendary. That token gains haste." }
                : new[] { "The \"legend rule\" doesn't apply to tokens you control.", "you may pay {1}. If you do, create a token that's a copy of it. That token gains haste. Sacrifice it at the beginning of the next end step." })
                Assert.True(says.Contains(part, StringComparison.Ordinal), $"{f} says: {part}\n{says}");
        }
        string echo = Describe.Card(Db().Get("z_echo"), Db()), each = Describe.Card(Db().Get("z_each"), Db());
        Assert.True(echo.Contains("copy of z_echo. Exile that token at the beginning of the next end step.", StringComparison.Ordinal), echo);
        Assert.True(each.Contains("At the beginning of each combat, create a token that's a copy of z_each. That token gains haste and trample.", StringComparison.Ordinal), each);
    }

    [MtgTest]
    public static void Test_CopyToken_NearMisses_Refused()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); const string it = "\"target\":{\"of\":\"permanent\",\"ref\":\"triggerObject\"}";
        string A(string ability) => ",\"abilities\":[" + ability + "]"; string Enter(string effects, string source = "\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"") => A("{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{" + source + "}},\"effects\":[" + effects + "]}");
        string Copy(string more) => "{\"node\":\"copyPermanent\"," + more + "}"; string Rule(string affected, string more = "\"duration\":\"whileSourceRemains\"") => A("{\"kind\":\"static\",\"static\":\"noLegendRule\"," + more + (affected == "" ? "" : ",\"affected\":" + affected) + "}");
        const string yours = "{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\"", pay = "{\"node\":\"pay\",\"mana\":\"{1}\",\"optional\":true},";
        foreach (var (more, ok) in new[] { (Enter(Copy(it)), true), (Enter(Copy(it + ",\"except\":{\"supertypes\":[\"Legendary\"]},\"gains\":[\"flying\"],\"atNextEndStep\":\"exile\"")), true), (Enter(pay + Copy(it + ",\"ifYouDid\":true")), true),
            (Enter(pay + Copy(it)), false) /* made whether it was paid or not */, (Enter(pay.Replace("{1}", "{X}") + Copy(it + ",\"ifYouDid\":true")), false), (Enter(Copy(it), "\"self\":true"), false) /* its own entry has no "it" */,
            (Enter(Copy(it + ",\"except\":{\"supertypes\":[\"Basic\"]}")), false), (Enter(Copy(it + ",\"except\":{\"types\":[\"Creature\"]}")), false), (Enter(Copy(it + ",\"gains\":[]")), false), (Enter(Copy(it + ",\"gains\":[\"haste\",\"haste\"]")), false),
            (Enter(Copy(it + ",\"gains\":[\"ward\"]")), false), (Enter(Copy(it + ",\"atNextEndStep\":\"destroy\"")), false), (Enter(Copy("\"target\":{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]}")), false),
            (A(Combat(This)), true), (A(Combat(This).Replace("\"controller\":\"you\",", "\"controller\":\"opponent\",")), false), (A(Combat(This).Replace("\"of\":\"any\"", "\"of\":\"permanent\"")), false), (A(Combat(it)), false) /* no object */,
            (Rule(yours + "}"), true), (Rule(yours + ",\"token\":true}"), true), (Rule(yours + ",\"types\":[\"Creature\"]}"), true), (Rule(""), false), (Rule(yours.Replace(",\"controller\":\"you\"", "") + "}"), false), (Rule(yours + ",\"other\":true}"), false),
            (Rule("{\"self\":true}"), false), (Rule(yours + "}", "\"duration\":\"indefinite\""), false), (Rule(yours + "}", "\"duration\":\"asLongAs\",\"while\":{\"condition\":\"enduringStory\"}"), false) })
        {
            string card = C("z_try", "Artifact", "{1}", more); var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.45\",\"cards\":[" + card + "]}").All.First();
            Assert.Equal(ok, d.Supported, card + ": " + d.UnsupportedReason); Assert.Equal(ok, oracle.Check(card, "0.45").Supported, "oracle: " + card);
        }
    }

    // ------------------------------------------------------------------ Helm of the Host
    private static (GameEngine Eng, int Helm, int King) Helmed(ulong seed, string creature = King, params (int, string)[] more)
    {
        var eng = Game(seed, more.Prepend((0, creature)).Prepend((0, Helm)).ToArray(), "z_clone"); int h = One(eng, Helm, 0), k = One(eng, creature, 0); Attach(eng, h, k); return (eng, h, k);
    }

    /// <summary>707.2, 707.9b, 507.1; [wotc] 2018-04-27: what is printed and nothing else, not legendary, with haste; it may attack in that same combat; only on your turn.</summary>
    [MtgTest]
    public static void Test_Helm_APrintedNonlegendaryTokenWithHaste()
    {
        foreach (var (ablation, looks) in new[] { (GameEngine.CopyTokenAblation.None, "z_king 2/2 haste"), (GameEngine.CopyTokenAblation.CountersCopied, "z_king 3/3 haste"), (GameEngine.CopyTokenAblation.LegendaryKept, "") }) With(ablation, () =>
        {
            var (eng, h, k) = Helmed(104000, King, (0, "embercleave")); Attach(eng, One(eng, "embercleave", 0), k); eng.TestFact(new CounterChangedEvent(0, k, 1)); eng.TestFact(new ObjectTappedEvent(0, k, true));
            Assert.Equal("z_king 4/4 legendary", Look(eng, k), "a counter and a bonus"); Waiting(eng); Assert.Equal(0, Tokens(eng).Count, "nothing until it resolves"); Resolve(eng);
            Assert.Equal(looks, Looks(eng), $"{ablation}"); if (ablation != 0) return; // "legendary" kept: the legend rule takes the token
            int t = Tokens(eng).Single(); Assert.True(!O(eng, t).Tapped && O(eng, t) is { OwnerIndex: 0, ControllerIndex: 0, CommanderKey: null } && !Has(eng, t, "trample") && OnBf(eng, k), "untapped, yours, no Embercleave; both stay");
            LeaveForced.Until(eng, e => e.Pending is DeclareAttackersRequest); Assert.True(((DeclareAttackersRequest)eng.Pending!).LegalAttackers.Any(a => a.CreatureId == t), "it attacks in this combat");
            int turn = eng.State.TurnNumber; At(eng, TurnStep.End, turn + 1); Assert.Equal(1, Tokens(eng).Count + Tokens(eng, 1).Count, "nothing in the opponent's combat"); Assert.True(Has(eng, t, Keywords.Haste), "with no end");
            Waiting(eng); Resolve(eng); Assert.Equal("z_king 2/2 haste; z_king 2/2 haste", Looks(eng), "one more on your next turn"); Done(eng);
        });
    }

    /// <summary>707.2, 707.9b; [wotc] 2018-04-27: on a Clone, what the Clone copied. A copy of the token isn't legendary either and has no haste. The gained haste stays when Helm has gone.</summary>
    [MtgTest]
    public static void Test_Helm_AndCopiesOfCopies()
    {
        var (eng, h, k) = Helmed(104001); int c = EnterAs(eng, 0, k); // the legend rule keeps the older one (O-9): Helm's king
        Assert.True(c == -1 && OnBf(eng, k), "one legendary king is left"); Waiting(eng); Resolve(eng); int t = Tokens(eng).Single();
        int c2 = EnterAs(eng, 0, t); Assert.Equal("z_king 2/2", Look(eng, c2), "a Clone of the token: not legendary, no haste"); Assert.True(OnBf(eng, c2) && OnBf(eng, k), "beside the legend");
        eng.TestMoveObject(h, Zone.Graveyard); Assert.Equal("z_king 2/2 haste", Look(eng, t), "Helm gone: still haste"); Done(eng);
        (eng, h, k) = Helmed(104002, "z_echo"); eng.TestMoveObject(k, Zone.Graveyard); int king = Put(eng, 0, "z_echo"); c = EnterAs(eng, 0, king); Attach(eng, h, c); Waiting(eng);
        eng.TestMoveObject(h, Zone.Graveyard); eng.TestMoveObject(c, Zone.Hand); LeaveForced.Until(eng, e => e.State.Stack.All(i => i.DefinitionId != Helm) && e.Pending is PriorityActionRequest);
        Assert.True(Tokens(eng).Any(x => Look(eng, x) == "z_echo 1/1 haste"), "Helm and the Clone gone: still what the Clone was a copy of (608.2h): " + Looks(eng)); Done(eng);
    }

    /// <summary>The haste isn't copied: an Equipment that says nothing about haste, on Helm's token. Ablation: copied with it.</summary>
    [MtgTest]
    public static void Test_Helm_HasteIsNotCopied()
    {
        foreach (var (ablation, want) in new[] { (GameEngine.CopyTokenAblation.None, "z_king 2/2 haste; z_king 2/2"), (GameEngine.CopyTokenAblation.HasteCopied, "z_king 2/2 haste; z_king 2/2 haste") }) With(ablation, () =>
        {
            var (eng, h, k) = Helmed(104003, King, (0, "z_mirror")); Waiting(eng); Resolve(eng); int t = Tokens(eng).Single(); Attach(eng, One(eng, "z_mirror", 0), t); eng.TestMoveObject(h, Zone.Graveyard);
            Waiting(eng, "z_mirror"); Resolve(eng); Assert.Equal(want, Looks(eng), $"{ablation}"); Done(eng);
        });
    }

    /// <summary>608.2h, 111.12; [wotc] 2018-04-27: the creature equipped as the ability resolves; Helm gone: the one it was on, also when that has gone too; the creature alone gone, or nothing equipped: no token.</summary>
    [MtgTest]
    public static void Test_Helm_WhichCreature()
    {
        void Case(ulong seed, string what, string want, Action<GameEngine, int, int> then)
        {
            var (eng, h, k) = Helmed(seed, King, (0, "z_grey2")); Waiting(eng); then(eng, h, k); Resolve(eng); Assert.Equal(want, Looks(eng), what); Done(eng);
        }
        Case(104010, "moved in response", "z_grey2 1/1 haste", (e, h, k) => Attach(e, h, One(e, "z_grey2", 0)));
        Case(104011, "Helm destroyed", "z_king 2/2 haste", (e, h, k) => e.TestMoveObject(h, Zone.Graveyard));
        Case(104012, "Helm gone, then the creature", "z_king 2/2 haste", (e, h, k) => { e.TestMoveObject(h, Zone.Graveyard); e.TestMoveObject(k, Zone.Hand); });
        Case(104013, "the creature alone gone", "", (e, h, k) => e.TestMoveObject(k, Zone.Graveyard));
        Case(104014, "the creature gone, then Helm: it was on nothing as it left", "", (e, h, k) => { e.TestMoveObject(k, Zone.Graveyard); e.TestMoveObject(h, Zone.Graveyard); });
        var eng = Game(104015, new[] { (0, Helm), (0, King) }); Waiting(eng); Resolve(eng); Assert.Equal("", Looks(eng), "never equipped: it triggers and makes nothing"); Done(eng);
    }

    /// <summary>903.3: a copy of your commander is no commander. 500.8: a token in each combat of the turn.</summary>
    [MtgTest]
    public static void Test_Helm_Commander_AndTwoCombats()
    {
        var eng = BoardOn(Db(), 104020, new[] { 2, 0 }, new[] { (0, Helm) }, new[] { "z_grey2" }, new List<List<string>> { new() { King }, new() });
        int cmd = eng.State.Objects.Values.Single(o => o.CommanderKey != null).Id; var had = eng.State.Battlefield.ToHashSet(); eng.TestMoveObject(cmd, Zone.Battlefield); int k = eng.State.Battlefield.First(x => !had.Contains(x));
        Attach(eng, One(eng, Helm, 0), k); Waiting(eng); Resolve(eng); int t = Tokens(eng).Single(); Assert.True(EffectHooks.IsCommander(O(eng, k)) && !EffectHooks.IsCommander(O(eng, t)), "only the card is the commander");
        int turn = eng.State.TurnNumber; eng.TestFact(new ExtraPhaseAddedEvent(0, 0)); At(eng, TurnStep.Main2); Assert.Equal((2, turn), (Tokens(eng).Count, eng.State.TurnNumber), "a token each"); Done(eng);
    }

    /// <summary>507.1: "at the beginning of each combat" also triggers in the opponent's; two keywords gained; the copies trigger too, and a token of a creature that makes tokens is a full copy.</summary>
    [MtgTest]
    public static void Test_BeginningOfCombat_EachPlayers()
    {
        var eng = Game(104021, new[] { (1, "z_each") }); int turn = eng.State.TurnNumber; At(eng, TurnStep.Main2, turn); Assert.Equal(1, Tokens(eng, 1).Count, "in player 0's combat, for player 1");
        Assert.True(Has(eng, Tokens(eng, 1)[0], Keywords.Haste) && Has(eng, Tokens(eng, 1)[0], "trample"), "both keywords"); At(eng, TurnStep.Main2, turn + 1); Assert.Equal(3, Tokens(eng, 1).Count, "and in player 1's: each of the two"); Done(eng);
    }

    /// <summary>Helm on the legendary Depala: two Depalas give each other +1/+1. Konda's Banner may target the token, which isn't legendary, and stays where it was (701.3b).</summary>
    [MtgTest]
    public static void Test_Helm_Depala_KondasBanner()
    {
        var (eng, h, k) = Helmed(104022, Depala, (0, Konda)); int b = One(eng, Konda, 0); Waiting(eng); Resolve(eng); int t = Tokens(eng).Single();
        Assert.Equal("depala_pilot_exemplar 4/4 legendary|depala_pilot_exemplar 4/4 haste", Look(eng, k) + "|" + Look(eng, t), "each other's +1/+1"); Attach(eng, b, k); At(eng, TurnStep.Main2);
        eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Red, 2)); Ok(ActivatedAbilityTests.Act(eng, 0, b, 0, target: t)); Resolve(eng); Assert.Equal<int?>(k, EffectHooks.HostOf(O(eng, b), eng.State)?.Id, "it doesn't move"); Done(eng);
    }

    // ------------------------------------------------------------------ Cadric, Soul Kindler
    /// <summary>118.12, 707.5, 603.7, 603.2; [wotc] 2022-09-09: one payment, one token with haste, the copied "enters" abilities work, no trigger for the token, gone at this turn's end step. Declined: nothing.</summary>
    [MtgTest]
    public static void Test_Cadric_PaysCopiesAndSacrifices()
    {
        var eng = Game(104030, new[] { (0, Cadric) }, "z_herald", King); int life = eng.State.Players[0].Life, turn = eng.State.TurnNumber; int h = Put(eng, 0, "z_herald"); Pay(eng); Resolve(eng); int t = Tokens(eng).Single();
        Assert.Equal("z_herald 2/2 legendary haste", Looks(eng), "with its own counter, beside the first"); Assert.True(OnBf(eng, h) && eng.State.Players[0].Life == life + 6, "both gained life");
        Assert.Equal(1, eng.Log.OfType<TriggerPlacedEvent>().Count(e => e.DefinitionId == Cadric), "the token sets nothing off"); At(eng, TurnStep.Main2); Assert.True(OnBf(eng, t), "until the end step");
        At(eng, TurnStep.End); Assert.True(eng.State.TurnNumber == turn && !OnBf(eng, t) && OnBf(eng, h), "sacrificed; the card stays"); Done(eng);
        eng = Game(104029, new[] { (0, Cadric) }, "z_slow"); Put(eng, 0, "z_slow"); Pay(eng); Resolve(eng); Assert.True(O(eng, Tokens(eng).Single()).Tapped, "the copied \"enters tapped\""); Done(eng);
        eng = Game(104031, new[] { (0, Cadric), (1, Cadric) }, King); Put(eng, 0, King); Pay(eng, false); Resolve(eng); Assert.Equal(0, Tokens(eng).Count, "declined"); Put(eng, 0, "plateau"); Assert.True(eng.State.Stack.IsEmpty, "not legendary"); Done(eng);
    }

    /// <summary>608.2h; [wotc] 2022-09-09: the permanent was returned, stolen, or was a Clone of a legend that has gone: it may still be paid for and is copied as it last existed.</summary>
    [MtgTest]
    public static void Test_Cadric_TheOriginalHasChanged()
    {
        foreach (int i in new[] { 0, 1, 2 })
        {
            var eng = Game(104032 + (ulong)i, new[] { (0, Cadric), (1, King) }, King, "z_clone"); int k = i == 2 ? EnterAs(eng, 0, One(eng, King, 1)) : Put(eng, 0, King); Assert.Equal("z_king 2/2 legendary", Look(eng, k), "it entered as a legend");
            LeaveForced.Until(eng, e => e.State.Stack.Any() && e.Pending is PriorityActionRequest); if (i == 1) Steal(eng, k, 1); else eng.TestMoveObject(k, Zone.Hand);
            Pay(eng); Resolve(eng); Assert.Equal("z_king 2/2 legendary haste", Looks(eng), new[] { "returned to hand", "stolen", "a Clone, returned to hand" }[i]); Done(eng);
        }
    }

    /// <summary>707.2, 715.4, 603.7b: Embercleave's copy attaches itself; Bofur is copied as the creature; Mithril Coat during the end step: its copy lasts until the next turn's. Ablation: "next" is always this turn.</summary>
    [MtgTest]
    public static void Test_Cadric_RealCards()
    {
        var eng = Game(104040, new[] { (0, Cadric) }, "embercleave", "bofur_reliable_guardian"); int c = One(eng, Cadric, 0); Put(eng, 0, "embercleave"); Pay(eng); Resolve(eng); int t = Tokens(eng).Single();
        Assert.Equal<int?>(c, EffectHooks.HostOf(O(eng, t), eng.State)?.Id, "the copy's own enters ability"); Assert.Equal((6, 5), (EffectHooks.FullPower(O(eng, c), eng.State, eng.Cards), EffectHooks.FullToughness(O(eng, c), eng.State, eng.Cards)), "both Embercleaves");
        Put(eng, 0, "bofur_reliable_guardian"); Pay(eng); Resolve(eng); Assert.Equal("bofur_reliable_guardian 1/1 legendary haste", Look(eng, Tokens(eng).Last()), "the creature"); At(eng, TurnStep.End); Assert.Equal(0, Tokens(eng).Count, "both sacrificed"); Done(eng);
        foreach (var (ablation, left) in new[] { (GameEngine.CopyTokenAblation.None, 0), (GameEngine.CopyTokenAblation.AlwaysThisTurn, 1) }) With(ablation, () =>
        {
            var eng = Game(104041, new[] { (0, Cadric) }, "mithril_coat"); int turn = eng.State.TurnNumber; At(eng, TurnStep.End, turn); Put(eng, 0, "mithril_coat"); Pay(eng); Resolve(eng);
            Assert.True(eng.State.Step == TurnStep.End && eng.State.TurnNumber == turn && Tokens(eng).Count == 1, "made in the end step"); At(eng, TurnStep.Main2, turn + 1); Assert.Equal(1, Tokens(eng).Count, "still there on the next turn");
            At(eng, TurnStep.End, turn + 1); Assert.Equal(left, Tokens(eng).Count, $"that turn's end step: {ablation}"); if (ablation == 0) Done(eng);
        });
    }

    /// <summary>603.7c, 701.21a, 400.7: a stolen token isn't sacrificed; one that has gone is nothing; Cadric gone changes nothing. "Exile it" takes a stolen one too.</summary>
    [MtgTest]
    public static void Test_Cadric_TheDelayedSacrifice()
    {
        foreach (int i in new[] { 0, 1, 2 })
        {
            var eng = Game(104050 + (ulong)i, new[] { (0, Cadric) }, King); Put(eng, 0, King); Pay(eng); Resolve(eng); int t = Tokens(eng).Single(), turn = eng.State.TurnNumber;
            if (i == 2) eng.TestMoveObject(All(eng, King, 0).First(x => !O(eng, x).IsToken), Zone.Hand); // else the legend rule takes the token when Cadric goes
            if (i == 0) Steal(eng, t, 1); else eng.TestMoveObject(i == 1 ? t : One(eng, Cadric, 0), Zone.Graveyard);
            Assert.Equal(i == 2 ? 1 : 0, Tokens(eng).Count, "after that"); At(eng, TurnStep.End, turn); Assert.Equal((0, i == 0 ? 1 : 0), (Tokens(eng).Count, Tokens(eng, 1).Count), new[] { "stolen: it stays", "gone", "Cadric gone: still sacrificed" }[i]);
            At(eng, TurnStep.End, turn + 1); Assert.Equal(i == 0 ? 1 : 0, Tokens(eng, 1).Count, "and never later"); Done(eng);
        }
        var g = Game(104053, new[] { (0, "z_echo") }); Waiting(g, "z_echo"); Resolve(g); int e2 = Tokens(g).Single(); Steal(g, e2, 1); int now = g.State.TurnNumber; At(g, TurnStep.End, now); Assert.Equal(0, Tokens(g, 1).Count, "exiled, whoever has it");
        Assert.True(g.Log.OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == e2 && m.NewObject.Zone == Zone.Exile), "to exile"); Done(g);
    }

    /// <summary>704.5j; [wotc] 2022-09-09: with Cadric your tokens are left out: one card and any number of tokens stay; of two cards one goes. Without him the tokens count. "You" is his controller, whoever that is.</summary>
    [MtgTest]
    public static void Test_Cadric_LegendRule()
    {
        void Token(GameEngine eng, int p, int n = 1) { for (int i = 0; i < n; i++) eng.TestFact(new TokenCreatedEvent(0, new GameObject(eng.State.NextObjectId, King, p, p, Zone.Battlefield, false, 0, 0, eng.State.TurnNumber) { IsToken = true }, "test", null)); }
        int Kings(GameEngine eng, int p) => eng.State.Battlefield.Count(x => O(eng, x).DefinitionId == King && EffectHooks.DerivedController(O(eng, x), eng.State, eng.Cards) == p);
        string Count(GameEngine eng, int p = 0) => $"{Kings(eng, p) - Tokens(eng, p).Count(t => O(eng, t).DefinitionId == King)} cards {Tokens(eng, p).Count(t => O(eng, t).DefinitionId == King)} tokens";
        foreach (var (ablation, want) in new[] { (GameEngine.CopyTokenAblation.None, "1 cards 2 tokens"), (GameEngine.CopyTokenAblation.TokensInLegendGroups, "1 cards 0 tokens") }) With(ablation, () =>
        {
            var eng = Game(104060, new[] { (0, King), (0, Cadric) }, King); Token(eng, 0, 2); LeaveForced.Until(eng, e => e.State.Stack.IsEmpty && e.Pending is PriorityActionRequest); Assert.Equal(want, Count(eng), $"a card and two tokens: {ablation}"); if (ablation != 0) return;
            Put(eng, 0, King); Assert.Equal("1 cards 2 tokens", Count(eng), "two cards: one of them goes, no token"); Pay(eng, false); Resolve(eng); Token(eng, 1, 2); Resolve(eng); Assert.Equal("0 cards 1 tokens", Count(eng, 1), "the opponent's own two");
            Steal(eng, One(eng, Cadric, 0), 1); Token(eng, 1, 2); Resolve(eng); Assert.Equal("1 cards 0 tokens", Count(eng), "stolen: yours count again, one is left"); Assert.Equal("0 cards 3 tokens", Count(eng, 1), "and theirs don't"); Done(eng);
        });
        var box = Game(104061, new[] { (0, "z_box"), (0, King), (1, King) }, King); Put(box, 0, King); Token(box, 0); Resolve(box); Assert.Equal("2 cards 1 tokens", Count(box), "\"permanents you control\": none of yours counts");
        int left = box.Log.Count; box.TestMoveObject(One(box, "z_box", 0), Zone.Graveyard); Resolve(box); Assert.Equal("1 cards 0 tokens", Count(box), "without it"); Done(box);
        var gone = Game(104062, new[] { (0, Cadric) }, King); Put(gone, 0, King); Pay(gone); Resolve(gone); gone.TestMoveObject(One(gone, Cadric, 0), Zone.Graveyard); Resolve(gone); Assert.Equal("1 cards 0 tokens", Count(gone), "Cadric gone: the next check takes the newer one (O-9)"); Done(gone);
    }

    /// <summary>Cadric copies the legendary Konda's Banner: the token enters attached to nothing, stays beside the first, takes only a legendary creature, and the two bonuses add up.</summary>
    [MtgTest]
    public static void Test_Cadric_KondasBanner()
    {
        var eng = Game(104070, new[] { (0, Cadric), (0, "z_none") }, Konda); int c = One(eng, Cadric, 0), bear = One(eng, "z_none", 0); int b = Put(eng, 0, Konda); Pay(eng); Resolve(eng); int t = Tokens(eng).Single();
        Assert.True(OnBf(eng, b) && EffectHooks.HostOf(O(eng, t), eng.State) == null, "both stay; attached to nothing"); int own = EffectHooks.FullPower(O(eng, c), eng.State, eng.Cards);
        Attach(eng, t, bear); Resolve(eng); Assert.True(EffectHooks.HostOf(O(eng, t), eng.State) == null, "not on a creature that isn't legendary"); Attach(eng, b, c); Attach(eng, t, c); Resolve(eng);
        Assert.Equal((own + 4, 1), (EffectHooks.FullPower(O(eng, c), eng.State, eng.Cards), EffectHooks.FullPower(O(eng, bear), eng.State, eng.Cards)), "+2/+2 from each"); Done(eng);
    }

    /// <summary>D102: what an ordering question says: the delayed sacrifices name their tokens, and a beginning-of-combat trigger what set it off.</summary>
    [MtgTest]
    public static void Test_CopyToken_OrderingTexts()
    {
        var eng = Game(104080, new[] { (0, Helm), (0, Cadric) }, King, "z_herald"); foreach (var id in new[] { King, "z_herald" }) { Put(eng, 0, id); Pay(eng); Resolve(eng); }
        At(eng, TurnStep.Main2); var helm = eng.TriggerItem(0, eng.Log.OfType<TriggerQueuedEvent>().Last(e => e.Trigger.DefinitionId == Helm).Trigger);
        Assert.True(helm.Text.StartsWith("At the beginning of combat on your turn, create a token", StringComparison.Ordinal) && helm.Cause!.EndsWith("'s combat began", StringComparison.Ordinal), helm.Text + " | " + helm.Cause);
        TestHelpers.AutoOptionalUse = true; LeaveForced.Until(eng, e => e.Pending is TriggerOrderRequest); var q = (TriggerOrderRequest)eng.Pending!;
        Assert.Equal("Sacrifice z_herald.|Sacrifice z_king.", string.Join("|", q.Items!.Value.Select(i => i.Text).OrderBy(x => x, StringComparer.Ordinal)), "one for each token");
        Assert.True(q.Items.Value.All(i => i.SourceName == "Cadric, Soul Kindler" && i.Cause!.EndsWith("end step began", StringComparison.Ordinal)), "whose and why"); FuzzTests.ValidateState(eng); At(eng, TurnStep.End); Assert.Equal(0, Tokens(eng).Count, "both gone"); Done(eng);
    }

    /// <summary>D104 (303.4f): a copy that would enter as an Aura isn't made; an entry choice isn't asked for a token (O-47).</summary>
    [MtgTest]
    public static void Test_CopyToken_NamedLimits()
    {
        string aura = C("z_oath", "Enchantment", "{1}", Legend + ",\"subtypes\":[\"Aura\"],\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"enchant\",\"selector\":{\"of\":\"permanent\",\"types\":[\"Creature\"]}}]"); var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.45\",\"cards\":[" + aura + "]}").All.First(); Assert.True(d.Supported, d.UnsupportedReason);
        var eng = BoardOn(new CardDatabase(Db().All.Append(d)), 104090, new[] { 4, 0 }, new[] { (0, Cadric) }, new[] { "z_oath" }); eng.TestMoveObject(Put(eng, 0, "z_oath", Zone.Hand), Zone.Battlefield);
        if (eng.Pending is not (PriorityActionRequest or OptionalEffectRequest)) TestHelpers.AutoHandleNonPriority(eng);
        Pay(eng); Resolve(eng); Assert.Equal(0, Tokens(eng).Count, "no token"); Done(eng);
    }
}
