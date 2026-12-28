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

/// <summary>Convoke, improvise, mana that triggers when spent, and what happens as a cast is paid (D97; ruling ENGINE-2026-12-24-convoke, mtg-reviewer notes/convoke-walkthrough.md).
/// Rulings on convoke: Wizards 2024-01-12 (Obelisk of Urd) unless a date is given. Every scenario ends with ValidateState and replay equality (Done).</summary>
public static class ConvokeTests
{
    // ------------------------------------------------------------------ cards
    private const string You = "{\"of\":\"player\",\"controller\":\"you\"}", Cv = ",\"keywords\":[\"convoke\"]";
    private static string Gain(string n) => "{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":" + You + "}";
    private static string Shot(string id, string cost, string more = "") => C(id, "Instant", Cv + Sp(more + "\"targets\":\"none\",\"effects\":[" + Gain("3") + "]"), cost);
    private static string Body(string id, string cost, int p = 1, string more = "", string types = "Creature") => C(id, types, $",\"power\":{p},\"toughness\":3" + more, cost);
    private static string Makes(string color, string costs, string more = "") => "{\"kind\":\"activated\",\"costs\":[" + costs + "],\"effects\":[{\"node\":\"addMana\",\"color\":\"" + color + "\",\"target\":" + You + more + "}]}";
    private const string Tap = "{\"cost\":\"tap\"}", Sac = "{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}";
    internal static readonly string[] Files = { "obelisk-of-urd", "the-wandering-rescuer", "path-of-ancestry" };
    private const string Obelisk = "obelisk_of_urd", Rescuer = "the_wandering_rescuer", Path = "path_of_ancestry";
    private static readonly string FiliAndKili = "{\"id\":\"fili_and_kili\",\"oracleId\":\"fili_and_kili\",\"name\":\"Fíli and Kíli, Joyous\",\"text\":\"Haste\\n{T}: Add {R}{R}. Spend this mana only to cast Dwarf, Equipment, and Saga spells.\",\"manaCost\":\"{2}{R}\",\"supertypes\":[\"Legendary\"],\"types\":[\"Creature\"],\"subtypes\":[\"Dwarf\",\"Bard\"],\"power\":3,\"toughness\":3,\"keywords\":[\"haste\"],\"abilities\":["
            + Makes("R", Tap, ",\"amount\":2,\"spendOnly\":{\"cast\":{\"of\":\"spell\",\"anySubtypes\":[\"Dwarf\",\"Equipment\",\"Saga\"]}}") + "]}";
    private static readonly string CarnelianOrb = "{\"id\":\"carnelian_orb\",\"oracleId\":\"carnelian_orb\",\"name\":\"Carnelian Orb of Dragonkind\",\"text\":\"{T}: Add {R}. If that mana is spent on a Dragon creature spell, it gains haste until end of turn.\",\"manaCost\":\"{2}{R}\",\"types\":[\"Artifact\"],\"abilities\":["
            + Makes("R", Tap, ",\"rider\":{\"spentOn\":{\"of\":\"spell\",\"types\":[\"Creature\"],\"subtypes\":[\"Dragon\"]},\"grantKeyword\":\"haste\",\"duration\":\"untilEndOfTurn\"}") + "]}";
    private static readonly string HavenDragon = "{\"id\":\"haven_dragon\",\"oracleId\":\"haven_dragon\",\"name\":\"Haven, two of its three abilities\",\"types\":[\"Land\"],\"abilities\":[" + Makes("C", Tap) + ","
            + Makes("W", Tap, ",\"orColors\":[\"U\",\"B\",\"R\",\"G\"],\"spendOnly\":{\"cast\":{\"of\":\"spell\",\"types\":[\"Creature\"],\"subtypes\":[\"Dragon\"]}}") + "]}";
    private static readonly string[] Extra =
    {
        Body("v_w", "{W}"), Body("v_g", "{G}"), Body("v_wg", "{W}{G}"), Body("v_none", "{0}"), Body("v_big", "{W}", 5), Body("v_sam", "{W}", 1, ",\"subtypes\":[\"Samurai\"]"),
        Body("v_dork", "{W}", 0, ",\"keywords\":[\"haste\"],\"abilities\":[" + Makes("G", Tap) + "]"), Body("v_ring", "{W}", 0, ",\"keywords\":[\"haste\"],\"abilities\":[" + Makes("C", Tap, ",\"amount\":2") + "]"),
        Shot("v_c", "{2}{C}"), Shot("v_hy", "{W/U}{W/B}"), Shot("v_two", "{2/W}{G}"), Shot("v_ph", "{1}{W/P}"), Shot("v_ww", "{W}"), Shot("v_three", "{3}"), Shot("v_dis", "{2}", "\"additionalCosts\":[{\"cost\":\"discard\",\"count\":1}],"),
        C("v_x", "Instant", Cv + Sp("\"targets\":\"none\",\"effects\":[" + Gain("{\"kind\":\"x\"}") + "]"), "{X}{W}"),
        C("v_imp", "Instant", ",\"keywords\":[\"improvise\"]" + Sp("\"targets\":\"none\",\"effects\":[" + Gain("3") + "]"), "{3}{U}"), C("v_rock", "Artifact", ""),
        C("v_petal", "Artifact", ",\"abilities\":[" + Makes("R", Sac) + "]"), C("v_less", "Enchantment", ",\"abilities\":[{\"kind\":\"costModifier\",\"appliesTo\":\"spell\",\"direction\":\"reduce\",\"amount\":{\"mana\":\"{2}\"},\"affected\":{\"of\":\"spell\"}}]"),
        C("v_see", "Enchantment", ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"becomesTapped\",\"source\":{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}},\"effects\":[" + Gain("1") + "]}]"),
        FiliAndKili, CarnelianOrb, HavenDragon, // step 1: the real cards; Haven of the Spirit Dragon without its third ability, so under a made-up name
        Body("v_dwarf", "{1}{R}{R}", 2, ",\"subtypes\":[\"Dwarf\"]"), Body("v_cvdwarf", "{1}{R}{R}{W}", 2, Cv + ",\"subtypes\":[\"Dwarf\"]"), Body("v_xdwarf", "{X}{R}", 2, ",\"subtypes\":[\"Dwarf\"]"), Body("v_dragon", "{2}{R}", 4, ",\"subtypes\":[\"Dragon\"]"),
        C("v_gun", "Artifact", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{2}\"}],\"effects\":[" + Gain("1") + "]}]"),
        // Path of Ancestry
        C("v_echo", "Enchantment", ",\"abilities\":[{\"kind\":\"static\",\"static\":\"extraTrigger\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Land\"],\"controller\":\"you\"},\"duration\":\"whileSourceRemains\"}]"),
        C("v_boss", "Creature", ",\"supertypes\":[\"Legendary\"],\"colorIdentity\":[\"W\"],\"subtypes\":[\"Samurai\",\"Human\"],\"power\":2,\"toughness\":5", "{W}"), C("v_boss2", "Creature", ",\"supertypes\":[\"Legendary\"],\"colorIdentity\":[\"R\",\"W\"],\"subtypes\":[\"Dwarf\"],\"power\":2,\"toughness\":5", "{R}{W}"),
        C("v_grey", "Creature", ",\"supertypes\":[\"Legendary\"],\"subtypes\":[\"Golem\"],\"power\":2,\"toughness\":5", "{3}"), Body("v_equip", "{1}", 1, ",\"subtypes\":[\"Equipment\"]", "Artifact Creature"),
        Body("v_sam1", "{1}", 1, ",\"subtypes\":[\"Samurai\"]"), Body("v_sam2", "{2}", 1, ",\"subtypes\":[\"Samurai\"]"), Body("v_cvsam", "{2}", 1, Cv + ",\"subtypes\":[\"Samurai\"]"), Body("v_bear", "{1}", 1, ",\"subtypes\":[\"Bear\"]"), C("v_one", "Instant", Sp("\"targets\":\"none\",\"effects\":[" + Gain("1") + "]"), "{1}"),
    };
    internal static string FileText(string n) => File.ReadAllText(V06GridTests.RepoFile($"src/MtgEngine.Tests/data/shapes/convoke-{n}.json"));
    private static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.43\",\"cards\":[" + string.Join(",", cards) + "]}";
    private static CardDefinition Load(string card, string v = "0.43") => DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First();
    private static readonly string[] Changelings = // D106
    {
        Body("v_every", "{1}", 1, ",\"subtypes\":[\"Shapeshifter\"],\"keywords\":[\"changeling\"]"),
        C("v_every_boss", "Creature", ",\"supertypes\":[\"Legendary\"],\"colorIdentity\":[\"W\"],\"subtypes\":[\"Shapeshifter\"],\"keywords\":[\"changeling\"],\"power\":2,\"toughness\":5", "{W}"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = DbM().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Files.SelectMany(f => DslLoader.LoadFromJson(FileText(f)).All).Concat(DslLoader.LoadFromJson(Doc(Extra)).All).Concat(DslLoader.LoadFromJson(Doc(Changelings).Replace("0.43", "0.46")).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }

    // ------------------------------------------------------------------ playing
    private static (int, string)[] Mine(params (string Id, int N)[] cards) => cards.SelectMany(c => Enumerable.Repeat((0, c.Id), c.N)).ToArray();
    private static GameEngine Game(ulong seed, (int P, string Id)[] perms, params string[] spells) => BoardOn(Db(), seed, new[] { 0, 0, 0 }, perms, spells.Concat(new[] { "w_kill", "v_petal", Obelisk, Rescuer }).Distinct().ToArray());
    /// <summary>The same with player 0's commanders.</summary>
    private static GameEngine With(ulong seed, string[] bosses, (int P, string Id)[] perms, params string[] spells)
        => BoardOn(Db(), seed, new[] { 0, 0, 0 }, perms, spells, Enumerable.Range(0, 3).Select(p => p == 0 ? bosses.ToList() : new List<string>()).ToList());
    private static void Pool(GameEngine eng, params (ManaColor C, int N)[] mana) { foreach (var (c, n) in mana) eng.TestFact(new ManaAddedEvent(0, 0, c, n)); }
    private static GameEngine Announce(GameEngine eng, string card, params (ManaColor C, int N)[] mana) { int h = Put(eng, 0, card, Zone.Hand); PassTo(eng, 0); Pool(eng, mana); Ok(Start(eng, 0, h, -1)); return eng; }
    private static ManaSourcesRequest Asked(GameEngine eng) => eng.Pending as ManaSourcesRequest ?? throw new Exception("asks how to pay, not " + eng.Pending?.GetType().Name);
    /// <summary>Answer with the permanents of these ids tapped (null: for {1}) and these sources (by object, the first use), then pay the rest by the usual rule.</summary>
    private static SubmitResult Taps(GameEngine eng, int[] sources, params (int Id, ManaColor? For)[] taps)
    {
        var q = Asked(eng);
        var r = eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, 0, sources.Select(s => q.Options.ToList().FindIndex(o => o.ObjectId == s)).ToImmutableArray())
            { Convoke = taps.Select(t => q.Convoke!.Value.IndexOf(new ConvokeOption(t.Id, t.For)) is >= 0 and var i ? i : throw new Exception($"no option ({t.Id}, {t.For})")).ToImmutableArray() });
        if (r.Ok) Rest(eng); else { FuzzTests.ValidateState(eng); Assert.True(ReferenceEquals(q, eng.Pending), "a refusal leaves the question (I15)"); }
        return r;
    }
    private static void Rest(GameEngine eng) { if (eng.Pending is ManaPaymentRequest m) Ok(eng.SubmitDecision(new ManaPaymentResponse(m.RequestId, m.PlayerIndex, null))); }
    private static void Suggested(GameEngine eng) { var q = Asked(eng); Ok(eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, q.PlayerIndex, q.Suggested) { Convoke = q.SuggestedConvoke })); Rest(eng); }
    private static bool OnStack(GameEngine eng, string id) => eng.State.Stack.Any(i => i.Kind == StackItemKind.Spell && i.DefinitionId == id);
    private static int Tapped(GameEngine eng, string id) => All(eng, id, 0).Count(x => O(eng, x).Tapped);
    private static int Left(GameEngine eng) => eng.State.Players[0].Mana.Total;
    private static int Scries(GameEngine eng) => eng.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.DefinitionId == Path);
    private static bool Has(GameEngine eng, int id, string kw) => EffectHooks.HasKeyword(O(eng, id), kw, eng.State, eng.Cards);
    private static void Fails(string what, Action run) { bool ok = true; try { run(); ok = false; } catch (Exception e) when (e.Message != what) { Console.WriteLine($"  ablation: {what}: {e.Message.Split('\n')[0]}"); } if (!ok) throw new Exception(what + ": the ablation made no difference"); }

    // ------------------------------------------------------------------ step 1: the mistakes in today's payment, with the real cards
    [MtgTest]
    public static void Test_Pay_FiliAndKili_LandIsOffered()
    {
        foreach (bool loose in new[] { true, false }) // the two {R} already in the pool; for {X}: the greatest X can be paid
        {
            var eng = Game(6000, new[] { (0, "fili_and_kili"), (0, "plateau") }, "v_dwarf", "v_xdwarf"); PassTo(eng, 0);
            Ok(Start(eng, 0, One(eng, "fili_and_kili", 0), 0)); Assert.Equal(2, Left(eng), "{R}{R} only for Dwarves");
            Announce(eng, loose ? "v_dwarf" : "v_xdwarf");
            if (!loose) { var x = (ChooseXRequest)eng.Pending!; Assert.Equal(2, x.Most, "X up to 2"); Ok(eng.SubmitDecision(new ChooseXResponse(x.RequestId, 0, 2))); }
            Assert.Equal(1, Asked(eng).Suggested.Length, "the land is suggested (601.2g)"); Suggested(eng);
            Assert.True(OnStack(eng, loose ? "v_dwarf" : "v_xdwarf") && Left(eng) == 0, "cast with all three"); Done(eng);
        }
    }

    [MtgTest]
    public static void Test_Pay_CarnelianOrb_HasteEitherWay()
    {
        void Run(int how, ConvokeAblation off = ConvokeAblation.None) // 0: tapped before; 1: while paying; 2: its mana in the pool and two lands while paying
        {
            var eng = Game(6001, Mine(("carnelian_orb", 1), ("plateau", 2)), "v_dragon"); eng.TestConvokeAblation = off; PassTo(eng, 0);
            if (how != 1) Ok(Start(eng, 0, One(eng, "carnelian_orb", 0), 0));
            if (how == 0) foreach (int l in All(eng, "plateau", 0)) Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, 0, PriorityActionType.ActivateManaAbility, l, 0)));
            Announce(eng, "v_dragon"); if (how != 0) Suggested(eng); else Rest(eng);
            TestHelpers.ResolveAll(eng); Assert.True(Has(eng, One(eng, "v_dragon", 0), "haste"), $"way {how}: the Dragon has haste (106.6)"); Done(eng);
        }
        for (int how = 0; how < 3; how++) Run(how);
        Fails("the tag of mana made while paying is lost", () => Run(1, ConvokeAblation.TagLost));
    }

    /// <summary>106.6, 500.5: Haven's mana is for Dragons only; an ability's payment and mana kept until end of turn use the same step.</summary>
    [MtgTest]
    public static void Test_Pay_Haven_KeptMana_Ability()
    {
        var eng = Game(6002, Mine(("haven_dragon", 1), ("plateau", 2)), "v_dragon"); PassTo(eng, 0); int h = One(eng, "haven_dragon", 0);
        Ok(Start(eng, 0, h, 0)); if (eng.Pending is ManaChoiceRequest mc) Ok(eng.SubmitDecision(new ManaChoiceResponse(mc.RequestId, 0, mc.Options.IndexOf(ManaColor.Red))));
        Announce(eng, "v_dragon"); Suggested(eng); Assert.True(OnStack(eng, "v_dragon"), "cast"); Done(eng);
        // an ability: {R} kept until end of turn is in the pool; the Orb is used while paying: both piles are seen, and the kept one stays kept
        eng = Game(6003, Mine(("v_gun", 1), ("plateau", 1), ("carnelian_orb", 1))); PassTo(eng, 0); eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Red, 1, new ManaPile(ManaColor.Colorless, 0, "savage_ventmaw", 0, Kept: true)));
        Ok(Start(eng, 0, One(eng, "v_gun", 0), 0)); int orb = One(eng, "carnelian_orb", 0), land = One(eng, "plateau", 0);
        var q = Asked(eng); int Opt(int o) => q.Options.ToList().FindIndex(x => x.ObjectId == o); Assert.Equal(1, q.Suggested.Length, "one more mana");
        Ok(eng.SubmitDecision(new ManaSourcesResponse(q.RequestId, 0, ImmutableArray.Create(Opt(land), Opt(orb))))); FuzzTests.ValidateState(eng);
        if (eng.Pending is AbilityManaPaymentRequest am) Ok(eng.SubmitDecision(new AbilityManaPaymentResponse(am.RequestId, 0, 0)));
        Assert.Equal(1, Left(eng), "three made, two paid"); Assert.True(eng.Log.OfType<ManaAddedEvent>().Last().Tag is { SourceDefinitionId: "carnelian_orb" } && eng.State.Players[0].Mana.Tagged.Length == 1, "both piles were seen; one is left"); Done(eng);
    }

    // ------------------------------------------------------------------ what a creature pays, which creatures, never more, once each
    [MtgTest]
    public static void Test_Convoke_Obelisk_SixCreatures_NoMana()
    {
        var eng = Announce(Game(6010, Mine(("v_w", 7))), Obelisk); var ws = All(eng, "v_w", 0); int mana = eng.Log.OfType<ManaAddedEvent>().Count();
        Assert.True(!Taps(eng, Array.Empty<int>(), ws.Select(w => (w, (ManaColor?)null)).ToArray()).Ok, "seven for {6}: one pays for nothing (ruling 2024-09-20)");
        Assert.True(!Taps(eng, Array.Empty<int>(), (ws[0], null), (ws[0], null)).Ok, "once each");
        Assert.Equal((6, 0), (Asked(eng).SuggestedConvoke!.Value.Length, Asked(eng).Suggested.Length), "six suggested");
        Suggested(eng); Assert.Equal((6, mana, true), (Tapped(eng, "v_w"), eng.Log.OfType<ManaAddedEvent>().Count(), OnStack(eng, Obelisk)), "six tapped, no mana (702.51a)");
        Done(eng);
    }

    [MtgTest]
    public static void Test_Convoke_Colours()
    {
        // Rescuer {3}{W}{W}: two white and three green; one white and four green can't
        var eng = Announce(Game(6011, Mine(("v_w", 2), ("v_g", 4))), Rescuer); var w = All(eng, "v_w", 0); var g = All(eng, "v_g", 0);
        Assert.True(!Taps(eng, Array.Empty<int>(), (w[0], ManaColor.White), (g[0], null), (g[1], null), (g[2], null)).Ok, "{W} left and nothing makes it");
        Assert.True(!Taps(eng, Array.Empty<int>(), (w[0], ManaColor.White), (w[1], null), (g[0], null), (g[1], null)).Ok, "a white creature picked as generic leaves {W}");
        Assert.True(!Taps(eng, Array.Empty<int>(), (w[0], ManaColor.White), (g[0], null), (g[1], null), (g[2], null), (g[3], null)).Ok, "four that aren't white are one too many");
        Ok(Taps(eng, Array.Empty<int>(), (w[0], ManaColor.White), (w[1], ManaColor.White), (g[0], null), (g[1], null), (g[2], null))); Assert.True(OnStack(eng, Rescuer), "cast"); Done(eng);
        int h; eng = Game(6012, Mine(("v_w", 1), ("v_g", 4)), Rescuer); h = Put(eng, 0, Rescuer, Zone.Hand); PassTo(eng, 0);
        Assert.False(((PriorityActionRequest)eng.Pending!).Available.Single(a => a.CardObjectId == h && a.Type == PriorityActionType.CastSpell).Affordable, "one white, four green: not on offer"); Assert.True(!Start(eng, 0, h, -1).Ok, "and refused"); Done(eng);
        // a white and green creature pays {1} or {W}; the owner chooses
        eng = Announce(Game(6013, Mine(("v_wg", 1), ("plateau", 1)), "v_ww"), "v_ww"); Assert.Equal(1, Asked(eng).Convoke!.Value.Length, "{W}: only as white"); Ok(Taps(eng, Array.Empty<int>(), (One(eng, "v_wg", 0), ManaColor.White))); Done(eng);
        // {2}{C}: a colourless creature is not {C} (702.51a)
        void Grey(ConvokeAblation off)
        {
            var e2 = Game(6014, Mine(("v_none", 3)), "v_c"); e2.TestConvokeAblation = off; int c = Put(e2, 0, "v_c", Zone.Hand); PassTo(e2, 0);
            if (Start(e2, 0, c, -1).Ok) throw new Exception("three colourless creatures were taken for {2}{C}");
            Pool(e2, (ManaColor.Colorless, 1)); Ok(Start(e2, 0, c, -1)); Assert.True(Asked(e2).Convoke!.Value.All(o => o.Pays == null), "only {1}"); Suggested(e2); Assert.Equal(2, Tapped(e2, "v_none"), "two for {2}"); Done(e2);
        }
        Grey(ConvokeAblation.None); Fails("a colourless creature pays {C}", () => Grey(ConvokeAblation.ColourlessIsC));
    }

    /// <summary>107.4e-f, printed order: hybrid, two-or-colour and Phyrexian symbols.</summary>
    [MtgTest]
    public static void Test_Convoke_HybridSymbols()
    {
        var eng = Announce(Game(6020, Mine(("v_w", 2)), "v_hy"), "v_hy"); Suggested(eng); Assert.Equal(2, Tapped(eng, "v_w"), "{W/U}{W/B}: two white creatures"); Done(eng);
        eng = Announce(Game(6021, Mine(("v_w", 1)), "v_hy"), "v_hy", (ManaColor.Blue, 1)); Ok(Taps(eng, Array.Empty<int>(), (One(eng, "v_w", 0), ManaColor.White))); Assert.Equal(0, Left(eng), "the white pick takes {W/B}, since {U} can't pay it"); Done(eng);
        eng = Announce(Game(6022, Mine(("v_g", 3)), "v_two"), "v_two"); Suggested(eng); Assert.Equal(3, Tapped(eng, "v_g"), "{2/W}{G}: one for {G}, two for the {2}"); Done(eng);
        eng = Announce(Game(6023, Mine(("v_w", 2)), "v_ph"), "v_ph"); int life = eng.State.Players[0].Life; var ws = All(eng, "v_w", 0);
        Ok(Taps(eng, Array.Empty<int>(), (ws[0], ManaColor.White), (ws[1], null))); Assert.Equal(life, eng.State.Players[0].Life, "a Phyrexian symbol a creature paid costs no life"); Done(eng);
        eng = Announce(Game(6024, Mine(("v_w", 1)), "v_ph"), "v_ph"); life = eng.State.Players[0].Life; Ok(Taps(eng, Array.Empty<int>(), (One(eng, "v_w", 0), null))); Assert.Equal(life - 2, eng.State.Players[0].Life, "or 2 life"); Done(eng);
    }

    /// <summary>Ruling: a creature tapped for mana, or sacrificed for it, can't convoke as well. Summoning sickness doesn't matter (302.6).</summary>
    [MtgTest]
    public static void Test_Convoke_OnceEach_SickCreature_Stolen()
    {
        void Twice(ConvokeAblation off)
        {
            var e2 = Game(6030, Mine(("v_dork", 1)), "v_hy", "v_two"); e2.TestConvokeAblation = off; int d = One(e2, "v_dork", 0); Announce(e2, "v_two", (ManaColor.Green, 1), (ManaColor.White, 0), (ManaColor.Red, 1));
            var r = Taps(e2, new[] { d }, (d, null)); if (r.Ok) throw new Exception("one creature paid twice"); Done(e2);
        }
        Twice(ConvokeAblation.None); Fails("a source and a convoker", () => Twice(ConvokeAblation.SourceAndTap));
        // sick (just put there) creatures, one of them borrowed: "you control" is read now
        var eng = Game(6031, new[] { (1, "v_big"), (0, "m_steal") }, "v_ww"); int big = One(eng, "v_big", 1); PassTo(eng, 0);
        ModesTests.Say(eng, Start(eng, 0, One(eng, "m_steal", 0), 0), null, null, big); TestHelpers.ResolveAll(eng); Announce(eng, "v_ww"); Suggested(eng); Assert.True(O(eng, big).Tapped, "the borrowed creature paid"); Done(eng);
        // an artifact that is a creature now can help (702.51a, layer 4)
        eng = Game(6034, Mine(("v_rock", 1)), "v_three"); int rock = One(eng, "v_rock", 0); eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, rock, "v_rock", "pump", 1, 1, "", "indefinite", null, false, seq, Origin: "resolution", AffectedIds: ImmutableArray.Create(rock), CreatedTurn: eng.State.TurnNumber)); eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, rock, "v_rock", "changeTypes", 0, 0, "", "indefinite", null, false, seq, Origin: "resolution", AffectedIds: ImmutableArray.Create(rock), CreatedTurn: eng.State.TurnNumber, AddTypes: ImmutableArray.Create("Creature")));
        PassTo(eng, 0); Announce(eng, "v_three", (ManaColor.Red, 2)); Suggested(eng); Assert.True(O(eng, rock).Tapped, "the animated artifact paid"); Done(eng);
        // its colours are read now (layer 5): a green creature made white pays {W}, and a white one made green can't
        foreach (var (id, to, pays) in new[] { ("v_g", "W", true), ("v_w", "G", false) })
        {
            eng = Game(pays ? 6035u : 6036u, Mine((id, 1), ("v_none", 1)), "v_ww", "v_two"); int c = One(eng, id, 0); eng.TestCreateEffect((e, seq) => new ContinuousEffectEntry(e, c, id, "changeColors", 0, 0, "", "indefinite", null, false, seq, Origin: "resolution", AffectedIds: ImmutableArray.Create(c), CreatedTurn: eng.State.TurnNumber, Colors: ImmutableArray.Create(to)));
            if (pays) { PassTo(eng, 0); Announce(eng, "v_ww"); Ok(Taps(eng, Array.Empty<int>(), (c, ManaColor.White))); Assert.True(O(eng, c).Tapped, "white now: it paid {W}"); }
            else { Announce(eng, "v_two", (ManaColor.White, 1), (ManaColor.Red, 1)); Assert.True(Asked(eng).Convoke!.Value.Contains(new ConvokeOption(c, ManaColor.Green)) && !Asked(eng).Convoke!.Value.Contains(new ConvokeOption(c, ManaColor.White)), "green now, white no more"); Suggested(eng); }
            Done(eng);
        }
        // planned for its mana first, tapped for convoke only when nothing else pays; the lowest power first
        eng = Announce(Game(6032, Mine(("v_ring", 1), ("v_big", 1), ("v_w", 1)), "v_three"), "v_three"); var q = Asked(eng); Assert.Equal(1, q.Suggested.Length, "two mana from it"); Assert.Equal(One(eng, "v_w", 0), q.Convoke!.Value[q.SuggestedConvoke!.Value.Single()].ObjectId, "the weakest"); Suggested(eng); Done(eng);
        eng = Announce(Game(6033, Mine(("v_dork", 1)), "v_ww"), "v_ww"); Suggested(eng); Assert.Equal((1, 0), (Tapped(eng, "v_dork"), eng.Log.OfType<ManaAddedEvent>().Count(m => m.PlayerIndex == 0 && m.Color == ManaColor.Green)), "a white creature that makes {G}: tapped for {W}"); Done(eng);
    }

    // ------------------------------------------------------------------ the total, X, the question
    [MtgTest]
    public static void Test_Convoke_AfterTheTotal()
    {
        // 702.51b: {3}{W}{W} with {2} less is {1}{W}{W}
        var eng = Announce(Game(6040, new[] { (0, "v_less") }.Concat(Mine(("v_w", 2), ("v_g", 2))).ToArray()), Rescuer); var w = All(eng, "v_w", 0); var g = All(eng, "v_g", 0);
        Assert.True(!Taps(eng, Array.Empty<int>(), (w[0], ManaColor.White), (w[1], ManaColor.White), (g[0], null), (g[1], null)).Ok, "one generic left after the reduction");
        Ok(Taps(eng, Array.Empty<int>(), (w[0], ManaColor.White), (w[1], ManaColor.White), (g[0], null))); Done(eng);
        // commander tax: the second cast costs {2} more, paid with creatures; {0} asks nothing
        eng = With(6041, new[] { Rescuer }, Mine(("v_w", 7))); int boss = eng.State.Command.Single(); PassTo(eng, 0); Ok(Start(eng, 0, boss, -1)); Assert.Equal(5, Asked(eng).Cost.Total, "first"); Suggested(eng);
        TestHelpers.ResolveAll(eng); eng.TestMoveObject(One(eng, Rescuer, 0), Zone.Command); foreach (int x in All(eng, "v_w", 0)) if (O(eng, x).Tapped) eng.TestFact(new ObjectTappedEvent(0, x, false)); PassTo(eng, 0);
        Ok(Start(eng, 0, eng.State.Command.Single(), -1)); Assert.Equal(7, Asked(eng).Cost.Total, "{2} tax"); Suggested(eng); Assert.Equal(7, Tapped(eng, "v_w"), "paid with creatures"); Done(eng);
        eng = Announce(Game(6042, Mine(("v_less", 2), ("v_w", 2)), "v_three"), "v_three"); Assert.False(eng.Pending is ManaSourcesRequest, "a total of {0}: no question"); Rest(eng); Assert.Equal(0, Tapped(eng, "v_w"), "none tapped"); Done(eng);
    }

    /// <summary>Rulings 2024-01-12 (March of the Multitudes): X first, counting the creatures; the player is asked even when mana alone is enough.</summary>
    [MtgTest]
    public static void Test_Convoke_X_AndAskedWhenManaIsEnough()
    {
        var eng = Announce(Game(6050, Mine(("v_w", 3), ("plateau", 1)), "v_x"), "v_x"); var x = (ChooseXRequest)eng.Pending!; Assert.Equal(3, x.Most, "one land and three creatures: X up to 3"); Assert.True(x.Description.Contains("creatures", StringComparison.Ordinal), x.Description);
        Ok(eng.SubmitDecision(new ChooseXResponse(x.RequestId, 0, 3))); int life = eng.State.Players[0].Life; Suggested(eng); TestHelpers.ResolveAll(eng); Assert.Equal(life + 3, eng.State.Players[0].Life, "X = 3"); Done(eng);
        eng = Announce(Game(6051, Mine(("v_w", 2)), "v_three"), "v_three", (ManaColor.Red, 3)); var q = Asked(eng); Assert.True(q.Suggested.IsEmpty && q.SuggestedConvoke!.Value.IsEmpty, "the pool pays: nothing suggested, but asked");
        Ok(Taps(eng, Array.Empty<int>(), (All(eng, "v_w", 0)[0], null))); Assert.Equal((1, 1), (Tapped(eng, "v_w"), Left(eng)), "one creature, two mana"); Done(eng);
        eng = Announce(Game(6052, Mine(("v_rock", 1)), "v_three"), "v_three", (ManaColor.Red, 3)); Assert.True(eng.Pending is ManaPaymentRequest, "no creature: not asked"); Rest(eng); Done(eng);
        eng = Announce(Game(6053, Mine(("v_rock", 3), ("v_none", 1)), "v_imp"), "v_imp", (ManaColor.Blue, 1)); Assert.True(Asked(eng).Convoke!.Value.Select(o => o.ObjectId).SequenceEqual(All(eng, "v_rock", 0)), "improvise (702.126a): artifacts, for generic mana"); Suggested(eng); Assert.Equal((3, 0), (Tapped(eng, "v_rock"), Left(eng)), "improvised"); Done(eng);
    }

    [MtgTest]
    public static void Test_Convoke_WithRestrictedMana_AndDiscard()
    {
        var eng = Game(6060, new[] { (0, "fili_and_kili"), (0, "plateau"), (0, "v_none") }, "v_cvdwarf"); PassTo(eng, 0); Ok(Start(eng, 0, One(eng, "fili_and_kili", 0), 0)); Announce(eng, "v_cvdwarf"); Suggested(eng);
        Assert.Equal((1, 1, 0), (Tapped(eng, "plateau"), Tapped(eng, "v_none"), Left(eng)), "the {R}{R}, the land and the creature together"); Done(eng);
        eng = Game(6061, Mine(("v_w", 2), ("v_see", 1)), "v_dis"); Announce(eng, "v_dis"); while (eng.Pending is AbilityCostChoiceRequest c) Ok(eng.SubmitDecision(new AbilityCostChoiceResponse(c.RequestId, 0, 0)));
        int from = eng.Log.Count; Suggested(eng); var log = eng.Log.Skip(from).ToList(); Assert.Equal((2, 1), (log.OfType<ObjectTappedEvent>().Count(), log.OfType<ObjectMovedZoneEvent>().Count(m => m.Reason.Contains("discard", StringComparison.Ordinal))), "each tapped once, one card discarded");
        TestHelpers.AutoHandleNonPriority(eng); Assert.True(eng.State.Stack.Length == 3 && eng.State.Stack[0].Kind == StackItemKind.Spell, "becomes-tapped triggers go above the spell"); Done(eng);
    }

    // ------------------------------------------------------------------ the last look, a player leaves (800.4a, 734.1)
    /// <summary>A sacrificed source waits on a 616.1 choice; then the same creatures are tapped. If the owner of a borrowed one leaves meanwhile, the cast is taken back.</summary>
    [MtgTest]
    public static void Test_Convoke_SacrificedSource_Pause_AndLeave()
    {
        void Run(bool leave, ConvokeAblation off = ConvokeAblation.None)
        {
            var eng = Game(6070, new[] { (0, "v_petal"), (0, "v_w"), (0, "v_w"), (1, "v_big"), (0, "m_steal"), (2, "w_void"), (2, "w_void2") }, "v_three", "v_c"); eng.TestConvokeAblation = off; int big = One(eng, "v_big", 1), petal = One(eng, "v_petal", 0); PassTo(eng, 0);
            ModesTests.Say(eng, Start(eng, 0, One(eng, "m_steal", 0), 0), null, null, big); TestHelpers.ResolveAll(eng); Announce(eng, "v_three");
            Ok(Taps(eng, new[] { petal }, (big, null), (All(eng, "v_w", 0)[0], null))); var order = eng.Pending as ReplacementOrderRequest ?? throw new Exception("setup: the sacrifice waits on an order, not " + eng.Pending?.GetType().Name);
            Assert.False(O(eng, big).Tapped, "tapped only after the mana abilities (601.2g-h)");
            if (leave) { eng.LeavePlayer(1); FuzzTests.ValidateState(eng); order = eng.Pending as ReplacementOrderRequest ?? order; }
            if (eng.Pending is ReplacementOrderRequest o) Ok(eng.SubmitDecision(new ReplacementOrderResponse(o.RequestId, o.PlayerIndex, o.CandidateReplacementIds)));
            if (leave) Assert.Equal((0, 1, true, false), (Tapped(eng, "v_w"), Left(eng), eng.State.Players[0].Hand.Any(x => O(eng, x).DefinitionId == "v_three"), OnStack(eng, "v_three")), "taken back: nothing tapped, the {R} stays, the card in hand (734.1)");
            else Assert.Equal((1, true, 0, true), (Tapped(eng, "v_w"), O(eng, big).Tapped, Left(eng), OnStack(eng, "v_three")), "the same two are tapped");
            Assert.True(eng.Pending is PriorityActionRequest { PlayerIndex: 0 }, "the caster has priority"); Done(eng);
        }
        Run(false); Run(true); Fails("no look before paying", () => Run(true, ConvokeAblation.NoLastLook));
        // asked again from the live state while the question is open
        var e2 = Game(6071, new[] { (0, "v_w"), (0, "v_w"), (1, "v_big"), (0, "m_steal"), (0, "plateau"), (0, "plateau") }, "v_three"); int b = One(e2, "v_big", 1); PassTo(e2, 0);
        ModesTests.Say(e2, Start(e2, 0, One(e2, "m_steal", 0), 0), null, null, b); TestHelpers.ResolveAll(e2); Announce(e2, "v_three"); Assert.Equal(3, Asked(e2).Convoke!.Value.Length, "three can help");
        e2.LeavePlayer(1); FuzzTests.ValidateState(e2); Assert.Equal(2, Asked(e2).Convoke!.Value.Length, "asked again without it"); Suggested(e2); Assert.True(OnStack(e2, "v_three"), "cast"); Done(e2);
        // the caster leaves: the cast is dropped
        e2 = Announce(Game(6072, Mine(("v_w", 3)), "v_three"), "v_three"); e2.LeavePlayer(0); FuzzTests.ValidateState(e2); Assert.False(OnStack(e2, "v_three"), "dropped"); Done(e2);
    }

    // ------------------------------------------------------------------ The Wandering Rescuer
    [MtgTest]
    public static void Test_Rescuer_SavesTheTarget_FollowsTheStatus()
    {
        var eng = Game(6080, Mine(("v_w", 5)).Append((1, "m_bear")).ToArray(), Rescuer); int w = All(eng, "v_w", 0)[0], kill = Put(eng, 1, "w_kill", Zone.Hand); int mine = Put(eng, 0, Rescuer, Zone.Hand);
        PassTo(eng, 1); Say(eng, Start(eng, 1, kill, -1), null, null, w); PassTo(eng, 0); Ok(Start(eng, 0, mine, -1)); Suggested(eng); Assert.Equal(5, Tapped(eng, "v_w"), "all five, the target too");
        TestHelpers.ResolveAll(eng); Assert.True(eng.State.Battlefield.Contains(w) && eng.State.Stack.IsEmpty, "their removal has an illegal target (608.2b, 702.11b)");
        int r = One(eng, Rescuer, 0); Assert.True(Has(eng, w, "hexproof") && !Has(eng, r, "hexproof"), "other tapped creatures, not itself");
        eng.TestFact(new ObjectTappedEvent(0, r, true)); Assert.False(Has(eng, r, "hexproof"), "not itself, also tapped");
        eng.TestFact(new ObjectTappedEvent(0, w, false)); Assert.False(Has(eng, w, "hexproof"), "lost as it untaps (110.5)"); eng.TestFact(new ObjectTappedEvent(0, w, true)); Assert.True(Has(eng, w, "hexproof"), "and back");
        PassTo(eng, 0); int own = Put(eng, 0, "w_kill", Zone.Hand); Say(eng, Start(eng, 0, own, -1), null, null, w); TestHelpers.ResolveAll(eng); Assert.False(eng.State.Battlefield.Contains(w), "your own spells may target them"); Done(eng);
    }

    /// <summary>508.1, 509.1: tapping an attacker for convoke doesn't take it out of combat. A vigilant attacker gains hexproof only once it is tapped.</summary>
    [MtgTest]
    public static void Test_Rescuer_AttackersStayInCombat()
    {
        var eng = Game(6081, Mine(("m_big", 2), ("v_w", 4)), Rescuer); int big = One(eng, "m_big", 0), vig = All(eng, "m_big", 0)[1]; int h = Put(eng, 0, Rescuer, Zone.Hand);
        var dar = TestHelpers.PassToDeclare(eng, 0); Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, ImmutableArray.Create(new AttackAssignment(big, 1), new AttackAssignment(vig, 1)))));
        eng.TestFact(new ObjectTappedEvent(0, vig, false)); PassTo(eng, 0); // as a vigilant attacker: attacking, untapped
        Ok(Start(eng, 0, h, -1)); var ws = All(eng, "v_w", 0); Ok(Taps(eng, Array.Empty<int>(), (ws[0], ManaColor.White), (ws[1], ManaColor.White), (ws[2], null), (ws[3], null), (vig, null)));
        Assert.True(O(eng, vig).Tapped && eng.State.Combat!.Attackers.Any(a => a.AttackerId == vig && !a.RemovedFromCombat), "still attacking"); Assert.False(Has(eng, big, "hexproof"), "not before the Rescuer is there");
        for (int i = 0; i < 12 && !eng.State.Stack.IsEmpty; i++) Ok(eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, eng.Pending.PlayerIndex, PriorityActionType.Pass)));
        Assert.True(Has(eng, big, "hexproof") && Has(eng, vig, "hexproof"), "tapped attackers are protected"); Done(eng);
    }

    // ------------------------------------------------------------------ Path of Ancestry
    private static GameEngine Paths(ulong seed, string[] bosses, int paths, string spell, int extra = 0, bool before = false, params (int, string)[] more)
    {
        var eng = With(seed, bosses, Mine((Path, paths), ("plateau", extra)).Concat(more).ToArray(), spell); foreach (int p in All(eng, Path, 0)) eng.TestFact(new ObjectTappedEvent(0, p, false)); PassTo(eng, 0);
        if (before) foreach (int p in All(eng, Path, 0)) { Ok(Start(eng, 0, p, 0)); if (eng.Pending is ManaChoiceRequest mc) Ok(eng.SubmitDecision(new ManaChoiceResponse(mc.RequestId, 0, 0))); }
        return eng;
    }
    private static void Pay(GameEngine eng) { if (eng.Pending is ManaSourcesRequest) Suggested(eng); else Rest(eng); }

    /// <summary>Rulings 2020-11-10, 2023-07-28: a scry for each mana spent, made before or while paying, with a commander of one colour or of two; it resolves before the spell.</summary>
    [MtgTest]
    public static void Test_Path_ScryForEachMana()
    {
        void Two(ConvokeAblation off) { var e2 = Paths(6090, new[] { "v_boss" }, 2, "v_sam2", before: true); e2.TestConvokeAblation = off; Announce(e2, "v_sam2"); Pay(e2); Assert.Equal(2, Scries(e2), "two Paths' mana: two triggers"); Done(e2); }
        foreach (bool before in new[] { true, false })
            foreach (string boss in new[] { "v_boss", "v_boss2" })
            {
                var eng = Paths(6091, new[] { boss }, 1, boss == "v_boss" ? "v_sam1" : "v_dwarf", 2, before); Announce(eng, boss == "v_boss" ? "v_sam1" : "v_dwarf"); Pay(eng);
                Assert.Equal(1, Scries(eng), $"{boss}, made {(before ? "before" : "while paying")}");
                if (boss == "v_boss") { Assert.True(eng.State.Stack.Length == 2 && eng.State.Stack[^1].Kind == StackItemKind.TriggeredAbility && eng.State.Stack[^1].SourceObjectId == One(eng, Path, 0), "above the spell, from Path"); ScryAll(eng); Assert.Equal(1, eng.Log.OfType<DecisionLoggedEvent>().Count(d => d.Request is ScryRequest), "scry 1"); }
                Done(eng);
            }
        Two(ConvokeAblation.None); Fails("one trigger for all the mana", () => { // two mana of one pile: Path untapped again between
            var e3 = Paths(6092, new[] { "v_boss" }, 1, "v_sam2", before: true); e3.TestConvokeAblation = ConvokeAblation.OneRiderTrigger; int p = One(e3, Path, 0); e3.TestFact(new ObjectTappedEvent(0, p, false)); Ok(Start(e3, 0, p, 0)); Announce(e3, "v_sam2"); Pay(e3); Assert.Equal(2, Scries(e3), "two mana from one Path"); });
        var e4 = Paths(6092, new[] { "v_boss" }, 1, "v_sam2", before: true); int q = One(e4, Path, 0); e4.TestFact(new ObjectTappedEvent(0, q, false)); Ok(Start(e4, 0, q, 0)); Announce(e4, "v_sam2"); Pay(e4); Assert.Equal(2, Scries(e4), "two mana from one Path in one spell: two triggers"); ScryAll(e4); Assert.Equal(2, e4.Log.OfType<DecisionLoggedEvent>().Count(d => d.Request is ScryRequest), "two separate scries"); Done(e4);
    }
    /// <summary>702.73a (D106): a changeling spell shares a creature type with every commander that has one, and any creature spell with a changeling commander.</summary>
    [MtgTest]
    public static void Test_Path_Changeling()
    {
        foreach (var (boss, spell) in new[] { ("v_boss", "v_every"), ("v_every_boss", "v_sam1"), ("v_every_boss", "v_every") })
        { var eng = Paths(6094, new[] { boss }, 1, spell, 2, true); Announce(eng, spell); Pay(eng); Assert.Equal(1, Scries(eng), $"{spell} with {boss}"); ScryAll(eng); Done(eng); }
    }
    private static void ScryAll(GameEngine eng)
    {
        for (int i = 0; i < 40 && !eng.State.Stack.IsEmpty; i++)
            if (eng.Pending is TriggerOrderRequest) TestHelpers.AutoHandleNonPriority(eng); else Ok(eng.Pending is ScryRequest s ? eng.SubmitDecision(new ScryResponse(s.RequestId, s.PlayerIndex, ImmutableArray<int>.Empty, s.Cards)) : eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, eng.Pending.PlayerIndex, PriorityActionType.Pass)));
    }

    [MtgTest]
    public static void Test_Path_WhichSpells()
    {
        int After(string[] bosses, string spell, int paths = 1, int lands = 0, Action<GameEngine>? then = null, params (int, string)[] more) { var eng = Paths(6100, bosses, paths, spell, lands, true, more); then?.Invoke(eng); Announce(eng, spell); Pay(eng); int n = Scries(eng); Done(eng); return n; }
        var sam = new[] { "v_boss" };
        Assert.Equal(0, After(sam, "v_bear"), "a Bear shares nothing"); Assert.Equal(0, After(sam, "v_one"), "a noncreature spell"); Assert.Equal(0, After(new[] { "v_boss" }, "v_equip"), "Equipment is no creature type (205.3m)");
        Assert.Equal(1, After(new[] { "v_grey", "v_boss" }, "v_sam1"), "two commanders: either counts");
        Assert.Equal(1, After(sam, "v_sam1", then: e => e.TestMoveObject(One(e, Path, 0), Zone.Graveyard)), "Path is gone: still triggers (603.7e)");
        // the commander itself, wherever it is and whoever controls it
        var eng = Paths(6101, sam, 1, "v_sam1", before: true); Ok(Start(eng, 0, eng.State.Command.Single(), -1)); Pay(eng); Assert.Equal(1, Scries(eng), "casting the commander itself: it shares with itself"); TestHelpers.ResolveAll(eng); Done(eng);
        eng = Paths(6102, sam, 1, "v_sam1", 0, true, (1, "m_steal")); eng.TestMoveObject(eng.State.Command.Single(), Zone.Battlefield); int boss = One(eng, "v_boss", 0); PassTo(eng, 1); Say(eng, Start(eng, 1, One(eng, "m_steal", 1), 0), null, null, boss); TestHelpers.ResolveAll(eng);
        Assert.Equal(1, O(eng, boss).ControllerIndex == 0 ? EffectHooks.DerivedController(O(eng, boss), eng.State, eng.Cards) : 1, "setup: an opponent controls it"); PassTo(eng, 0); if (Left(eng) == 1) { Announce(eng, "v_sam1"); Pay(eng); Assert.Equal(1, Scries(eng), "a commander an opponent controls is still yours (903.3)"); } Done(eng);
        // an activation's cost, a convoked creature, a countered spell, and a commander with no colours
        eng = Paths(6103, sam, 2, "v_sam1", 0, true, (0, "v_gun")); Ok(Start(eng, 0, One(eng, "v_gun", 0), 0)); if (eng.Pending is AbilityManaPaymentRequest a) Ok(eng.SubmitDecision(new AbilityManaPaymentResponse(a.RequestId, 0, 0))); Assert.Equal((0, 0), (Left(eng), Scries(eng)), "an ability's cost"); Done(eng);
        eng = Paths(6104, sam, 1, "v_cvsam", 0, true, (0, "v_w")); Announce(eng, "v_cvsam"); Suggested(eng); Assert.Equal((1, 1), (Scries(eng), Tapped(eng, "v_w")), "only Path's mana counts, not the creature"); Done(eng);
        eng = With(6105, sam, Mine((Path, 1)), "v_sam1", "m_counter"); eng.TestFact(new ObjectTappedEvent(0, One(eng, Path, 0), false)); int c = Put(eng, 0, "v_sam1", Zone.Hand), no = Put(eng, 1, "m_counter", Zone.Hand); PassTo(eng, 0); Ok(Start(eng, 0, c, -1)); Pay(eng); int spell = eng.State.Stack[0].StackId;
        PassTo(eng, 1); Say(eng, Start(eng, 1, no, -1), null, null, spell); ScryAll(eng); Assert.True(eng.Log.OfType<SpellResolvedEvent>().Any(r => r.Outcome == SpellOutcome.Counter) && All(eng, "v_sam1", 0).Count == 0 && eng.Log.OfType<DecisionLoggedEvent>().Count(d => d.Request is ScryRequest) == 1, "the spell is countered, the scry happens"); Done(eng);
        foreach (var none in new[] { Array.Empty<string>(), new[] { "v_grey" } }) { eng = Paths(6106, none, 1, "v_sam1", before: true); Assert.Equal(0, Left(eng), "no commander, or one with no colours: no mana (903.4f)"); Done(eng); }
    }

    /// <summary>603.2d: a delayed trigger isn't an ability of a permanent, so an effect that makes abilities trigger again doesn't double it. 613.1d: a commander on the battlefield has its types as they are now.</summary>
    [MtgTest]
    public static void Test_Path_NotDoubled_CurrentTypes()
    {
        var eng = Paths(6110, new[] { "v_boss" }, 1, "v_sam1", 0, true, (0, "v_echo")); Announce(eng, "v_sam1"); Pay(eng); Assert.Equal(1, Scries(eng), "one scry"); Done(eng);
        void Typed(ConvokeAblation off)
        {
            var e2 = Paths(6111, new[] { "v_boss" }, 1, "v_bear", 0, true); e2.TestConvokeAblation = off; e2.TestMoveObject(e2.State.Command.Single(), Zone.Battlefield); int b = One(e2, "v_boss", 0);
            e2.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, b, "v_boss", "changeTypes", 0, 0, "", "indefinite", null, false, seq, Origin: "resolution", AffectedIds: ImmutableArray.Create(b), CreatedTurn: e2.State.TurnNumber, AddSubtypes: ImmutableArray.Create("Bear")));
            PassTo(e2, 0); if (Left(e2) == 0) { eng.TestFact(new ObjectTappedEvent(0, One(e2, Path, 0), false)); } Announce(e2, "v_bear"); Pay(e2); Assert.Equal(1, Scries(e2), "it is a Bear now"); Done(e2);
        }
        Typed(ConvokeAblation.None); Fails("the commander's printed types", () => Typed(ConvokeAblation.PrintedCommander));
    }

    // ------------------------------------------------------------------ cards, loader, text
    [MtgTest]
    public static void Test_Convoke_Cards_CheckAndText()
    {
        foreach (var f in Files) Assert.True(CheckCard.RunJson(FileText(f)).Contains("\"pass\"", StringComparison.Ordinal), f + ": " + CheckCard.RunJson(FileText(f)));
        string Text(string id) => Describe.Card(Db().Get(id), Db());
        Assert.True(Text(Obelisk).Contains("Convoke.", StringComparison.Ordinal), Text(Obelisk)); Assert.True(Text(Rescuer).Contains("Other tapped creatures you control have hexproof", StringComparison.OrdinalIgnoreCase), Text(Rescuer));
        Assert.True(Text(Path).Contains("When that mana is spent to cast a creature spell that shares a creature type with your commander, scry 1.", StringComparison.Ordinal), Text(Path));
    }

    /// <summary>What isn't built is refused by name; the loader and the manifest agree.</summary>
    [MtgTest]
    public static void Test_Convoke_Refusals()
    {
        string group = "{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\",\"types\":[\"Creature\"]%}";
        string St(string node, string more, string body) => C("r", "Enchantment", ",\"abilities\":[{\"kind\":\"static\",\"duration\":\"whileSourceRemains\",\"static\":\"" + node + "\",\"affected\":" + group.Replace("%", more) + body + "}]");
        string Rider(string rider, string node = "addMana\",\"color\":\"W") => C("r", "Artifact", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[" + Tap + "],\"effects\":[{\"node\":\"" + node + "\",\"target\":" + You + ",\"rider\":" + rider + "}]}]");
        const string On = "\"spentOn\":{\"of\":\"spell\",\"types\":[\"Creature\"]}"; string scry = "{\"node\":\"scry\",\"count\":1,\"target\":" + You + "}";
        foreach (var (json, ok) in new[]
        {
            (Rider("{" + On + ",\"effects\":[" + scry + "," + Gain("2") + "]}"), true), (Rider("{" + On + ",\"effects\":[" + scry + "]}", "addManaIdentity"), true), (St("modifyPT", ",\"state\":[\"untapped\"]", ",\"power\":1,\"toughness\":1"), true),
            (Rider("{" + On + ",\"effects\":[" + scry + "],\"grantKeyword\":\"haste\",\"duration\":\"untilEndOfTurn\"}"), false), (Rider("{" + On + ",\"effects\":[]}"), false), (Rider("{" + On + "}"), false),
            (Rider("{" + On + ",\"effects\":[{\"node\":\"damage\",\"amount\":1,\"target\":{\"of\":\"any\",\"mode\":\"target\"}}]}"), false), (Rider("{" + On + ",\"effects\":[" + Gain("{\"kind\":\"eventAmount\"}") + "]}"), false),
            (St("grantKeyword", ",\"state\":[\"attacking\"]", ",\"keyword\":\"hexproof\""), false), (St("grantKeyword", ",\"state\":[\"attached\"]", ",\"keyword\":\"hexproof\""), false), (St("grantKeyword", ",\"state\":[\"tapped\",\"untapped\"]", ",\"keyword\":\"hexproof\""), false),
            (St("grantKeyword", "", ",\"keyword\":\"convoke\""), false), (St("grantKeyword", "", ",\"keyword\":\"improvise\""), false), (C("r", "Instant", ",\"keywords\":[\"delve\"]" + Sp("\"targets\":\"none\",\"effects\":[" + scry + "]")), false),
        })
        {
            var d = Load(json); Assert.Equal(ok, d.Supported, $"{json}: {d.UnsupportedReason}"); if (!ok) Assert.True(!string.IsNullOrEmpty(d.UnsupportedReason), "by name");
        }
        Assert.False(Load(Shot("r", "{2}"), "0.42").Supported, "convoke needs v0.43");
    }
}
