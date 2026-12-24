using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
// Slice D (ruling 19f32e5). D0: check-card runs the entry check on every permanent (lands included) and the published
// checker reads only its argument. D1/D2 tests are in this file too (commander-identity mana, Treasure).

namespace MtgEngine.Tests;

public static class DTests
{
    private const string GladeDoc =
        "{\"schemaVersion\":\"0.11\",\"cards\":[{\"id\":\"d_glade\",\"oracleId\":\"d_glade\",\"name\":\"Cinder Glade\",\"text\":\"({T}: Add {R} or {G}.)\\nThis land enters tapped unless you control two or more basic lands.\",\"types\":[\"Land\"],"
        + "\"subtypes\":[\"Mountain\",\"Forest\"],\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},"
        + "\"instead\":{\"node\":\"enterTapped\"},\"duration\":\"indefinite\",\"unless\":{\"condition\":\"controls\","
        + "\"selector\":{\"of\":\"permanent\",\"types\":[\"Land\"],\"supertypes\":[\"Basic\"]},\"atLeast\":2}}]}]}";

    private static string ReasonOf(string report, string card)
    {
        using var doc = JsonDocument.Parse(report);
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            if (r.GetProperty("card").GetString() == card)
                return r.GetProperty("outcome").GetString() + "|" + r.GetProperty("reason").GetString();
        return "missing";
    }

    [MtgTest]
    public static void Test_D0_CheckCard_LandReportsItsEntryCheck()
    {
        string r = ReasonOf(CheckCard.RunJson(GladeDoc), "d_glade");
        Assert.Equal("pass|smoke scenario completed; state valid; entry replacements ok (1 applied on entry, 1 with unless judged on the board); mana: {R}, {G}", r); // H1: Cinder Glade taps for mana (305.6)
    }

    [MtgTest]
    public static void Test_D0_Ablation_SkipEntryCheckOnLands_NoEntryNote()
    {
        CheckCard.TestSkipEntryCheckOnNonCreatures = true;
        try
        {
            string r = ReasonOf(CheckCard.RunJson(GladeDoc), "d_glade");
            Assert.Equal("pass|smoke scenario completed; state valid; mana: {R}, {G}", r); // the pre-D0 gap: the land's entry replacement goes unreported
        }
        finally { CheckCard.TestSkipEntryCheckOnNonCreatures = false; }
    }

    [MtgTest]
    public static void Test_D0_EmbeddedCardsEqualCardsJson()
    {
        // The published check-card stages from EmbeddedCards (it reads no file but its argument); it must be src/cards.json.
        string? path = null;
        string dir = System.IO.Directory.GetCurrentDirectory();
        for (int i = 0; i < 8 && dir != null && path == null; i++)
        {
            string p = System.IO.Path.Combine(dir, "src", "cards.json");
            if (System.IO.File.Exists(p)) path = p;
            dir = System.IO.Path.GetDirectoryName(dir)!;
        }
        Assert.NotNull(path, "src/cards.json not found from the working directory");
        using var a = JsonDocument.Parse(EmbeddedCards.Json);
        using var b = JsonDocument.Parse(System.IO.File.ReadAllText(path!));
        Assert.Equal(b.RootElement.GetRawText().Replace(" ", "").Replace("\n", "").Replace("\r", ""),
            a.RootElement.GetRawText().Replace(" ", "").Replace("\n", "").Replace("\r", ""));
    }

    // ================================================================== D1: addManaIdentity (INT-7; CR 903.4, 903.4a, 903.4f)
    private static string Doc(string ver, params string[] cards) => "{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + string.Join(",", cards) + "]}";
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private static readonly string IdentityAbility = "{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":[{\"node\":\"addManaIdentity\",\"target\":" + You + "}]}";
    // Command Tower (Commander Legends, cc1/8): "{T}: Add one mana of any color in your commander's color identity."
    internal static readonly string CommandTower = "{\"id\":\"d_tower\",\"oracleId\":\"d_tower\",\"name\":\"Command Tower\",\"types\":[\"Land\"],"
        + "\"text\":\"{T}: Add one mana of any color in your commander's color identity.\",\"abilities\":[" + IdentityAbility + "]}";
    // Arcane Signet: "{T}: Add one mana of any color in your commander's color identity." ({2} artifact)
    internal static readonly string ArcaneSignet = "{\"id\":\"d_signet\",\"oracleId\":\"d_signet\",\"name\":\"Arcane Signet\",\"manaCost\":\"{2}\",\"types\":[\"Artifact\"],"
        + "\"text\":\"{T}: Add one mana of any color in your commander's color identity.\",\"abilities\":[" + IdentityAbility + "]}";
    private static string Commander(string id, string name, string identity)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name + "\",\"manaCost\":\"{3}\",\"supertypes\":[\"Legendary\"],\"types\":[\"Creature\"],"
            + "\"subtypes\":[\"Dwarf\"],\"power\":3,\"toughness\":3,\"colorIdentity\":[" + identity + "],\"abilities\":[]}";
    // Test commanders: a red-white one (the deck's Dain of the Ancient Halls is R/W), a mono-green one, a colorless one, and a
    // blue + black pair (two commanders, 702.124).
    private static readonly string[] Commanders =
    {
        Commander("d_cmd_rw", "Red-White Test Commander", "\"R\",\"W\""), Commander("d_cmd_g", "Green Test Commander", "\"G\""),
        Commander("d_cmd_c", "Colorless Test Commander", ""), Commander("d_cmd_u", "Blue Test Partner", "\"U\""), Commander("d_cmd_b", "Black Test Partner", "\"B\""),
    };

    private static CardDatabase _d1Db = null!;
    private static CardDatabase D1Db()
    {
        if (_d1Db != null) return _d1Db;
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson(Doc("0.12", new[] { CommandTower, ArcaneSignet }.Concat(Commanders).ToArray())).All)
        {
            Assert.True(d.Supported, $"{d.Id}: {d.UnsupportedReason}");
            merged[d.Id] = d;
        }
        return _d1Db = new CardDatabase(merged.Values);
    }

    private static void Finish(GameEngine eng)
    {
        FuzzTests.ValidateState(eng);
        Assert.True(GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList())), "replay-from-log must equal live state");
    }

    /// <summary>Player 0 plays Command Tower in their first main phase and activates it. Returns the engine right after the
    /// activation (a ManaChoiceRequest pending, or priority back) and the player's pool before it.</summary>
    private static (GameEngine Eng, ManaPool Before, int LogAt) TapTower(string? commander, string? partner, GameEngine.DAblation abl, ulong seed)
    {
        var db = D1Db();
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2, Seed = seed, Cards = db,
            Decklists = new List<List<string>> { TestHelpers.Deck(("d_tower", 40)), TestHelpers.Deck(("forest", 40)) },
            CommanderDefIds = commander == null ? null : new List<string> { commander, null! },
            PartnerDefIds = partner == null ? null : new List<string?> { partner, null },
        });
        eng.TestDAblation = abl;
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.PassUntil(eng, e => e.State.Status == GameStatus.InProgress && e.State.Step == TurnStep.Main1 && e.State.ActivePlayer == 0
            && e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0, 1200);
        var p = (PriorityActionRequest)eng.Pending!;
        var play = p.Available.First(a => a.Type == PriorityActionType.PlayLand && a.DefinitionId == "d_tower");
        Assert.True(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, 0, PriorityActionType.PlayLand, play.CardObjectId)).Ok, "play Command Tower");
        int tower = eng.State.Battlefield.First(id => eng.State.Objects[id].DefinitionId == "d_tower");
        p = (PriorityActionRequest)eng.Pending!;
        var before = eng.State.Players[0].Mana; int at = eng.Log.Count;
        var r = eng.SubmitDecision(new PriorityActionResponse(p.RequestId, 0, PriorityActionType.ActivateAbility, tower, 0));
        Assert.True(r.Ok, "tap Command Tower: " + r.Rejection?.Reason);
        Assert.False(eng.Log.Skip(at).Any(e => e is AbilityActivatedEvent), "a mana ability (605.1a): no stack item (605.3b)");
        Assert.True(eng.State.Objects[tower].Tapped, "the {T} cost is paid");
        return (eng, before, at);
    }

    private static ManaPool Added(GameEngine eng, ManaPool before)
    {
        var a = eng.State.Players[0].Mana;
        return new ManaPool(a.White - before.White, a.Blue - before.Blue, a.Black - before.Black, a.Red - before.Red, a.Green - before.Green, a.Colorless - before.Colorless);
    }

    [MtgTest]
    public static void Test_D1_INT7_TwoColorCommander_ChooseEitherColor()
    {
        foreach (int pick in new[] { 0, 1 })
        {
            var (eng, before, _) = TapTower("d_cmd_rw", null, GameEngine.DAblation.None, 7101);
            var req = eng.Pending as ManaChoiceRequest ?? throw new Exception("a red-white commander: a color choice (the existing ManaChoiceRequest)");
            Assert.Equal("White,Red", string.Join(",", req.Options), "exactly the commander's colors, WUBRG order");
            Finish(eng);
            Assert.True(eng.SubmitDecision(new ManaChoiceResponse(req.RequestId, 0, pick)).Ok, "choose");
            var add = Added(eng, before);
            Assert.Equal(pick == 0 ? "1,0" : "0,1", $"{add.White},{add.Red}", "one mana of the chosen color");
            Assert.Equal(1, add.White + add.Blue + add.Black + add.Red + add.Green + add.Colorless, "exactly one mana");
            Finish(eng);
        }
    }

    [MtgTest]
    public static void Test_D1_INT7_MonoColorCommander_OfferedExactlyOneColor()
    {
        var (eng, before, at) = TapTower("d_cmd_g", null, GameEngine.DAblation.None, 7102);
        Assert.False(eng.Pending is ManaChoiceRequest, "one color in the identity: nothing to choose");
        var adds = eng.Log.Skip(at).OfType<ManaAddedEvent>().ToList();
        Assert.Equal(1, adds.Count, "one ManaAdded");
        Assert.Equal(ManaColor.Green, adds[0].Color, "the only color offered is green");
        Assert.Equal(1, Added(eng, before).Green, "{G}");
        Finish(eng);
    }

    private static void AssertNoMana(GameEngine eng, ManaPool before, int at, string why)
    {
        Assert.False(eng.Pending is ManaChoiceRequest, why + ": no choice");
        Assert.False(eng.Log.Skip(at).Any(e => e is ManaAddedEvent), why + ": no mana added");
        var add = Added(eng, before);
        Assert.Equal(0, add.White + add.Blue + add.Black + add.Red + add.Green + add.Colorless, why + ": the pool is unchanged (not {C})");
    }

    [MtgTest]
    public static void Test_D1_INT7_ColorlessCommander_NoMana_NotC()
    {
        var (eng, before, at) = TapTower("d_cmd_c", null, GameEngine.DAblation.None, 7103);
        AssertNoMana(eng, before, at, "a colorless identity");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_D1_INT7_NoCommander_NoMana()
    {
        var (eng, before, at) = TapTower(null, null, GameEngine.DAblation.None, 7104);
        AssertNoMana(eng, before, at, "no commander (903.4f)");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_D1_INT7_TwoCommanders_CombinedIdentity()
    {
        var (eng, before, _) = TapTower("d_cmd_u", "d_cmd_b", GameEngine.DAblation.None, 7105);
        var req = eng.Pending as ManaChoiceRequest ?? throw new Exception("blue + black commanders: a color choice");
        Assert.Equal("Blue,Black", string.Join(",", req.Options), "the combined identity");
        Assert.True(eng.SubmitDecision(new ManaChoiceResponse(req.RequestId, 0, 1)).Ok, "choose black");
        Assert.Equal(1, Added(eng, before).Black, "{B}");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_D1_Ablation_ColorlessGivesC_Fails()
    {
        var (eng, before, _) = TapTower("d_cmd_c", null, GameEngine.DAblation.IdentityColorlessGivesC, 7103);
        Assert.Equal(1, Added(eng, before).Colorless, "ablated: a colorless identity adds {C} (the colorless test then fails)");
    }

    [MtgTest]
    public static void Test_D1_Ablation_NoCommanderGivesAnyColor_Fails()
    {
        var (eng, _, _) = TapTower(null, null, GameEngine.DAblation.NoCommanderGivesAnyColor, 7104);
        Assert.True(eng.Pending is ManaChoiceRequest { Options.Length: 5 }, "ablated: no commander offers all five colors (the no-commander test then fails)");
    }

    [MtgTest]
    public static void Test_D1_Ablation_IgnorePartner_Fails()
    {
        var (eng, before, at) = TapTower("d_cmd_u", "d_cmd_b", GameEngine.DAblation.IgnorePartner, 7105);
        Assert.False(eng.Pending is ManaChoiceRequest, "ablated: only the first commander's identity, one color");
        Assert.Equal(1, Added(eng, before).Blue, "ablated: {U} only (the combined-identity test then fails)");
    }

    [MtgTest]
    public static void Test_D1_Load_TowerAndSignet_CheckCardPass_AndV012Gate()
    {
        foreach (var (card, id) in new[] { (CommandTower, "d_tower"), (ArcaneSignet, "d_signet") })
        {
            var d = DslLoader.LoadFromJson(Doc("0.12", card)).Get(id);
            Assert.True(d.Supported && d.Activated is { Count: 1 } && d.Activated[0].IsManaAbility, id + ": a mana ability (605.1a)");
            Assert.True(d.Activated![0].Effects[0].FromCommanderIdentity, id + ": reads the commander identity");
            string r = ReasonOf(CheckCard.RunJson(Doc("0.12", card)), id);
            Assert.True(r.StartsWith("pass|", StringComparison.Ordinal), id + " check-card: " + r);
            var old = DslLoader.LoadFromJson(Doc("0.11", card)).Get(id);
            Assert.False(old.Supported, id + " in a 0.11 file: addManaIdentity is not in 0.11 (I13)");
            Assert.Contains(old.UnsupportedReason ?? "", "addManaIdentity");
        }
        using var m = JsonDocument.Parse(DslCapabilities.ToJson());
        var node = m.RootElement.GetProperty("v06").GetProperty("effects").GetProperty("addManaIdentity");
        Assert.Equal("0.12", node.GetProperty("since").GetString());
        Assert.True(m.RootElement.GetProperty("v06").GetProperty("activatedTargets").GetProperty("addManaIdentity").EnumerateArray().Select(e => e.GetString()).SequenceEqual(new[] { "you" }), "target you");
    }

    // ================================================================== D2: the predefined Treasure token (CR 111.10a), createToken colors (R-2)
    // "Create a Treasure token." ({G} sorcery) and a {R} sorcery the forests can't pay for, so the Treasure's mana is needed.
    internal static readonly string Hoard = "{\"id\":\"d_hoard\",\"oracleId\":\"d_hoard\",\"name\":\"Hoard Test\",\"manaCost\":\"{G}\",\"types\":[\"Sorcery\"],"
        + "\"text\":\"Create a Treasure token.\",\"abilities\":[],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"createToken\",\"target\":" + You + ",\"predefined\":\"Treasure\"}]}}";
    private static readonly string Spark = "{\"id\":\"d_spark\",\"oracleId\":\"d_spark\",\"name\":\"Spark Test\",\"manaCost\":\"{R}\",\"types\":[\"Sorcery\"],"
        + "\"text\":\"You gain 1 life.\",\"abilities\":[],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"gainLife\",\"target\":" + You + ",\"amount\":1}]}}";
    private static string Soldiers(string extra) => "{\"id\":\"d_soldiers\",\"oracleId\":\"d_soldiers\",\"name\":\"Muster Test\",\"manaCost\":\"{W}\",\"types\":[\"Sorcery\"],"
        + "\"abilities\":[],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"createToken\",\"target\":" + You + ",\"name\":\"Soldier\",\"power\":1,\"toughness\":1,"
        + "\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"]" + extra + "}]}}";

    internal static CardDatabase D2Db()
    {
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson(Doc("0.12", Hoard, Spark)).All) { Assert.True(d.Supported, $"{d.Id}: {d.UnsupportedReason}"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }

    /// <summary>Player 0 casts Hoard Test (a Treasure enters), then, holding Spark Test, activates the Treasure for {R}. Returns the
    /// engine after the color choice, the Treasure's id and the log index before the activation.</summary>
    internal static (GameEngine Eng, int Treasure, int LogAt, int StackBefore) TreasureForRed(CardDatabase db, ulong seed, GameEngine.SbaAblation sba = GameEngine.SbaAblation.None)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2, Seed = seed, Cards = db,
            Decklists = new List<List<string>> { TestHelpers.Deck(("forest", 20), ("d_hoard", 10), ("d_spark", 10)), TestHelpers.Deck(("forest", 40)) },
        });
        eng.TestSbaAblation = sba;
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.DrawUntilHas(eng, 0, "d_hoard");
        TestHelpers.DrawUntilHas(eng, 0, "d_spark");
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "d_hoard"));
        TestHelpers.ResolveAll(eng);
        int treasure = eng.State.Battlefield.Single(id => eng.Cards.Get(eng.State.Objects[id].DefinitionId).Subtypes?.Contains("Treasure") == true);
        var p = (PriorityActionRequest)eng.Pending!;
        Assert.True(p.PlayerIndex == 0 && p.Available.Any(a => a.Type == PriorityActionType.ActivateAbility && a.CardObjectId == treasure), "the Treasure's ability is offered");
        int at = eng.Log.Count, stack = eng.State.Stack.Length;
        var r = eng.SubmitDecision(new PriorityActionResponse(p.RequestId, 0, PriorityActionType.ActivateAbility, treasure, 0));
        Assert.True(r.Ok, "activate the Treasure: " + r.Rejection?.Reason);
        var req = eng.Pending as ManaChoiceRequest ?? throw new Exception("one mana of any color: a color choice");
        Assert.Equal("White,Blue,Black,Red,Green", string.Join(",", req.Options), "any color (111.10a)");
        Assert.True(eng.SubmitDecision(new ManaChoiceResponse(req.RequestId, 0, 3)).Ok, "choose red");
        return (eng, treasure, at, stack);
    }

    [MtgTest]
    public static void Test_D2_Treasure_ManaForASpell_GoneAfterwards_NoStack()
    {
        var (eng, treasure, at, stack) = TreasureForRed(D2Db(), 7201);
        var tail = eng.Log.Skip(at).ToList();
        Assert.False(tail.Any(e => e is AbilityActivatedEvent), "605.3b: a mana ability never uses the stack");
        Assert.True(tail.Any(e => e is ManaAbilityActivatedEvent m && m.SourceObjectId == treasure), "logged as a mana ability activation");
        Assert.Equal(stack, eng.State.Stack.Length, "nothing went on the stack");
        Assert.False(eng.State.Battlefield.Contains(treasure), "the Treasure was sacrificed as a cost (701.21a)");
        int iSac = tail.FindIndex(e => e is ObjectMovedZoneEvent mv && mv.OldObjectId == treasure && mv.NewObject.Zone == Zone.Graveyard);
        int iAdd = tail.FindIndex(e => e is ManaAddedEvent a && a.Color == ManaColor.Red);
        Assert.True(iSac >= 0 && iAdd > iSac, "costs first ({T}, sacrifice), then one {R}");
        Assert.Equal(1, eng.State.Players[0].Mana.Red, "{R} in the pool");
        Finish(eng);
        // Spend it: the pool-first payment (DECISIONS D29) pays the {R} spell with the Treasure's mana.
        int life = eng.State.Players[0].Life;
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "d_spark"));
        Assert.Equal(0, eng.State.Players[0].Mana.Red, "the Treasure's {R} paid for Spark Test");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(life + 1, eng.State.Players[0].Life, "Spark Test resolved");
        Assert.False(eng.State.Objects.Values.Any(o => eng.Cards.Get(o.DefinitionId).Subtypes?.Contains("Treasure") == true),
            "the sacrificed Treasure ceased to exist (704.5d, slice E1): no Treasure object anywhere");
        Finish(eng);
    }

    [MtgTest]
    public static void Test_D2_Ablation_TreasureNoSacrifice_Fails()
    {
        DslLoader.TestDLoaderAblation = DslLoader.DLoaderAblation.TreasureNoSacrifice;
        CardDatabase db;
        try { db = D2Db(); } finally { DslLoader.TestDLoaderAblation = DslLoader.DLoaderAblation.None; }
        var (eng, treasure, _, _) = TreasureForRed(db, 7201);
        Assert.True(eng.State.Battlefield.Contains(treasure), "ablated: the Treasure stays (the gone-afterwards test then fails)");
    }

    [MtgTest]
    public static void Test_D2_Load_PredefinedTreasure_111_10a_AndGates()
    {
        var db = DslLoader.LoadFromJson(Doc("0.12", Hoard));
        var hoard = db.Get("d_hoard");
        Assert.True(hoard.Supported && hoard.Effect == CardEffect.CreateToken && hoard.TokenId != null, "createToken predefined loads");
        var t = db.Get(hoard.TokenId!);
        Assert.Equal("Treasure|Artifact|Treasure|0", $"{t.Name}|{string.Join(",", t.Types!)}|{string.Join(",", t.Subtypes!)}|{t.Colors!.Count}", "a colorless Treasure artifact (111.10a)");
        var ab = t.Activated!.Single();
        Assert.True(ab.IsManaAbility && ab.Costs.Tap && ab.Costs.SacrificeSelf && ab.Costs.Mana == null, "{T}, Sacrifice this token: a mana ability");
        Assert.Equal("White,Blue,Black,Red,Green", string.Join(",", ab.Effects.Single().Choice!.Value), "add one mana of any color");
        // I13: not in 0.11. 111.10 modifications are not implemented in 0.12 (named rejection).
        var old = DslLoader.LoadFromJson(Doc("0.11", Hoard)).Get("d_hoard");
        Assert.False(old.Supported, "predefined is not in 0.11");
        Assert.Contains(old.UnsupportedReason ?? "", "predefined");
        var mod = DslLoader.LoadFromJson(Doc("0.12", Hoard.Replace("\"predefined\":\"Treasure\"", "\"predefined\":\"Treasure\",\"name\":\"Gold\""))).Get("d_hoard");
        Assert.False(mod.Supported, "a modified predefined token is rejected by name");
        Assert.Equal(DslLoader.PredefinedModifiedReason, mod.UnsupportedReason ?? "");
        // Without predefined, name/power/toughness/types stay required.
        var bare = DslLoader.LoadFromJson(Doc("0.12", Hoard.Replace(",\"predefined\":\"Treasure\"", ""))).Get("d_hoard");
        Assert.False(bare.Supported, "createToken with neither predefined nor name is rejected");
        Assert.Contains(bare.UnsupportedReason ?? "", "missing 'name'");
        string r = ReasonOf(CheckCard.RunJson(Doc("0.12", Hoard)), "d_hoard");
        Assert.True(r.StartsWith("pass|", StringComparison.Ordinal), "check-card: " + r);
    }

    [MtgTest]
    public static void Test_D2_CreateToken_Colors_R2()
    {
        var white = DslLoader.LoadFromJson(Doc("0.12", Soldiers(",\"colors\":[\"W\"]")));
        Assert.Equal("W", string.Join(",", white.Get(white.Get("d_soldiers").TokenId!).Colors!), "a 1/1 white Soldier token");
        var none = DslLoader.LoadFromJson(Doc("0.12", Soldiers(",\"colors\":[]")));
        Assert.Equal(0, none.Get(none.Get("d_soldiers").TokenId!).Colors!.Count, "[] = colorless");
        var old = DslLoader.LoadFromJson(Doc("0.11", Soldiers(",\"colors\":[\"W\"]"))).Get("d_soldiers");
        Assert.False(old.Supported, "colors is not in 0.11 (I13)");
        DslLoader.TestDLoaderAblation = DslLoader.DLoaderAblation.IgnoreTokenColors;
        try
        {
            var abl = DslLoader.LoadFromJson(Doc("0.12", Soldiers(",\"colors\":[\"W\"]")));
            Assert.Equal(0, abl.Get(abl.Get("d_soldiers").TokenId!).Colors!.Count, "ablated: the colors slot is ignored (the white-Soldier assertion then fails)");
        }
        finally { DslLoader.TestDLoaderAblation = DslLoader.DLoaderAblation.None; }
    }
}
