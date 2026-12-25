using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.GameEngine;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>Modes, the two holes in replacement abilities, any graveyard, the equipped creature, "able to block do so", player hexproof and gift a card
/// (D95; ruling ENGINE-2026-12-24-modes-cast-choices and its walkthrough). Every scenario ends with ValidateState and replay equality (Done).</summary>
public static class ModesTests
{
    // ------------------------------------------------------------------ cards
    private const string U = "\"duration\":\"untilEndOfTurn\"", TC = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}", Me = "{\"of\":\"player\",\"controller\":\"you\"}";
    internal static string C(string id, string types, string more, string cost = "{0}") => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + string.Join(",", types.Split(' ').Select(t => "\"" + t + "\"")) + "]" + more + "}";
    internal static string Cr(string id, int p, int t, string more = "") => C(id, "Creature", $",\"power\":{p},\"toughness\":{t}" + more);
    internal static string Sp(string body) => ",\"spell\":{" + body + "}";
    private static string Kill => "{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"destroy\",\"target\":" + TC + "}]}";
    private static string Shrink => "{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"pump\",\"power\":-1,\"toughness\":-1," + U + ",\"target\":" + TC + "}]}";
    private static string Shot(string color, string id) => C(id, "Instant", Sp("\"targets\":\"targetAny\",\"effects\":[{\"node\":\"damage\",\"amount\":2,\"target\":{\"of\":\"any\",\"mode\":\"target\"}}]") + ",\"colors\":[\"" + color + "\"]");
    private static string Shield(string more, string instead = "\"node\":\"preventDamage\",\"amount\":\"all\",\"target\":\"you\"", string top = "")
        => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"damage\",\"scope\":\"you\"" + more + "},\"instead\":{" + instead + "},\"duration\":\"whileSourceRemains\"" + top + "}";
    private const string RedOnly = ",\"source\":{\"of\":\"any\",\"colors\":[\"R\"]}";
    internal static readonly string[] Files = { "return-to-nature", "umezawas-jitte", "tarrasque", "dawns-truce" };
    private static string FileText(string n) => File.ReadAllText(V06GridTests.RepoFile($"src/MtgEngine.Tests/data/shapes/modes-{n}.json"));
    private static readonly string[] Extra =
    {
        // Klauth's Will without its {X}: "Choose one. If you control a commander as you cast this spell, you may choose both instead."
        C("m_will", "Instant", Sp("\"modes\":{\"least\":1,\"most\":1,\"mostIf\":{\"most\":2,\"if\":{\"condition\":\"controlsCommander\"}},\"list\":[{\"effects\":[{\"node\":\"damage\",\"amount\":2,\"target\":{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"],\"notKeywords\":[\"flying\"]}}]},"
            + "{\"targets\":\"targetArtifact\",\"effects\":[{\"node\":\"destroy\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Artifact\"]}}]}]}")),
        C("m_two", "Instant", Sp("\"modes\":{\"least\":2,\"most\":2,\"list\":[" + Kill + "," + Shrink + ",{\"effects\":[{\"node\":\"gainLife\",\"amount\":3,\"target\":" + Me + "}]}]}")),
        C("m_mix", "Instant", Sp("\"modes\":{\"least\":1,\"most\":3,\"list\":[{\"targets\":\"targetArtifact\",\"effects\":[{\"node\":\"destroy\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Artifact\"]}}]},"
            + "{\"targets\":\"targetEnchantment\",\"effects\":[{\"node\":\"destroy\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Enchantment\"]}}]},{\"targets\":\"targetAny\",\"effects\":[{\"node\":\"damage\",\"amount\":2,\"target\":{\"of\":\"any\",\"mode\":\"target\"}}]}]}")),
        C("m_dear", "Instant", Sp("\"modes\":{\"least\":1,\"most\":2,\"list\":[" + Kill + ",{\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":" + Me + "}]}]}"), "{2}"),
        Cr("m_bear", 2, 2), Cr("m_boss", 4, 6, ",\"supertypes\":[\"Legendary\"]"), Cr("m_big", 4, 6, ",\"keywords\":[\"haste\"]"), Cr("m_bird", 1, 1, ",\"keywords\":[\"flying\"]"), Cr("m_menace", 3, 3, ",\"keywords\":[\"haste\",\"menace\"]"), Cr("m_wall", 0, 9), Cr("m_shy", 0, 9, ",\"keywords\":[\"cant_block\"]"),
        C("m_giftmode", "Instant", Sp("\"gift\":\"card\",\"modes\":{\"least\":1,\"most\":1,\"list\":[" + Kill + ",{\"effects\":[{\"node\":\"gainLife\",\"amount\":3,\"target\":" + Me + "}]}]}")), Cr("m_dragon", 4, 6, ",\"keywords\":[\"flying\",\"haste\"]"), Cr("m_twice", 2, 9, ",\"keywords\":[\"double_strike\",\"haste\"]"),
        C("m_steal", "Artifact", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}],\"effects\":[{\"node\":\"gainControl\",\"duration\":\"untilEndOfTurn\",\"target\":" + TC + "}]}]"),
        C("m_costly", "Instant", Sp("\"gift\":\"card\",\"additionalCosts\":[{\"cost\":\"discard\",\"count\":1}],\"effects\":[{\"node\":\"gainLife\",\"amount\":3,\"target\":" + Me + "}]")), C("m_relic", "Artifact Enchantment", ""),
        Shot("R", "m_red"), Shot("W", "m_white"), C("m_shield", "Enchantment", ",\"abilities\":[" + Shield(RedOnly) + "]"),
        C("m_floor", "Enchantment", ",\"abilities\":[" + Shield(RedOnly, "\"node\":\"lifeFloor\",\"amount\":19,\"target\":\"you\"") + "]"),
        C("m_kill", "Instant", Sp(Kill[1..^1])), C("m_counter", "Instant", Sp("\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"counter\",\"target\":{\"mode\":\"target\",\"of\":\"spell\"}}]")),
        C("m_lose", "Instant", Sp("\"targets\":\"targetPlayer\",\"effects\":[{\"node\":\"loseLife\",\"amount\":1,\"target\":{\"mode\":\"target\",\"of\":\"player\"}}]")),
    };
    private static CardDatabase? _db;
    internal static CardDatabase DbM() => _db ??= Build();
    private static CardDatabase Build()
    {
        var all = WardTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Files.SelectMany(f => DslLoader.LoadFromJson(FileText(f)).All).Concat(DslLoader.LoadFromJson(Doc(Extra)).All)) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return new CardDatabase(all.Values);
    }
    private static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.43\",\"cards\":[" + string.Join(",", cards) + "]}";
    private static CardDefinition Load(string card, string v = "0.43") => DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First();

    // ------------------------------------------------------------------ playing
    internal static ChooseModesResponse AnyModes(ChooseModesRequest q, Random rng)
        => new(q.RequestId, q.PlayerIndex, q.Options.Where(o => o.Legal).OrderBy(_ => rng.Next()).Take(rng.Next(q.Least, q.Most + 1)).Select(o => o.Index).ToImmutableArray());
    internal static GiftResponse AnyGift(GiftRequest q, Random rng) => new(q.RequestId, q.PlayerIndex, rng.Next(2) == 0 ? null : q.Opponents[rng.Next(q.Opponents.Length)]);

    /// <summary>What Say answers for X (D96).</summary>
    internal static int SayX = 2;
    /// <summary>Announce: cast the card (ability -1) or activate the ability. Returns what the engine said.</summary>
    internal static SubmitResult Start(GameEngine eng, int p, int obj, int ability)
        => eng.SubmitDecision(ability < 0 ? new PriorityActionResponse(((PriorityActionRequest)eng.Pending!).RequestId, p, PriorityActionType.CastSpell, obj)
            : new PriorityActionResponse(((PriorityActionRequest)eng.Pending!).RequestId, p, PriorityActionType.ActivateAbility, obj, ability));
    /// <summary>Answer the announcement's questions: these modes, this gift, these targets in order (none given: the first option), the usual payment.</summary>
    internal static void Say(GameEngine eng, SubmitResult started, int[]? modes, int? gift, params int[] targets)
    {
        Ok(started); int t = 0;
        Target Next(ImmutableArray<TargetOption> opts) { var o = t < targets.Length ? opts.FirstOrDefault(x => x.Id == targets[t]) ?? throw new Exception($"target {targets[t]} is not offered") : opts[0]; t++; return new Target(o.Type, o.Id); }
        for (int i = 0; i < 20 && eng.Pending is not (null or PriorityActionRequest); i++)
            switch (eng.Pending)
            {
                case AlternativeCostRequest w: Ok(eng.SubmitDecision(new AlternativeCostResponse(w.RequestId, w.PlayerIndex, CastWaysTests.PickWay(w)))); break; // D101
                case ChooseModesRequest m: Ok(eng.SubmitDecision(new ChooseModesResponse(m.RequestId, m.PlayerIndex, (modes ?? new[] { 0 }).ToImmutableArray()))); break;
                case TriggerOrderRequest: TestHelpers.AutoHandleNonPriority(eng); break;
                case ChooseXRequest x: Ok(eng.SubmitDecision(new ChooseXResponse(x.RequestId, x.PlayerIndex, SayX))); break;
                case TargetSelectionRequest { Min: 0 } s: // "up to": every target still named, or as many as allowed
                    var some = targets.Length > 0 ? targets.Skip(t).Where(id => s.Options.Any(o => o.Id == id)).ToArray() : s.Options.Take(s.Max!.Value).Select(o => o.Id).ToArray(); t += some.Length;
                    Ok(eng.SubmitDecision(new TargetSelectionResponse(s.RequestId, s.PlayerIndex, some.Select(id => new Target(TargetType.Permanent, id)).ToImmutableArray()))); break;
                case GiftRequest g: Ok(eng.SubmitDecision(new GiftResponse(g.RequestId, g.PlayerIndex, gift))); break;
                case TargetSelectionRequest s: Ok(eng.SubmitDecision(new TargetSelectionResponse(s.RequestId, s.PlayerIndex, ImmutableArray.Create(Next(s.Options))))); break;
                case AbilityTargetsRequest { TriggerId: null } a: Ok(eng.SubmitDecision(new AbilityTargetsResponse(a.RequestId, a.PlayerIndex, ImmutableArray.Create(Next(a.Options))))); break;
                case AbilityCostChoiceRequest c: Ok(eng.SubmitDecision(new AbilityCostChoiceResponse(c.RequestId, c.PlayerIndex, 0))); break;
                case AbilityManaPaymentRequest a: Ok(eng.SubmitDecision(new AbilityManaPaymentResponse(a.RequestId, a.PlayerIndex, 0))); break;
                case ManaSourcesRequest ms: Ok(eng.SubmitDecision(ManaSourcesBot.Respond(ms, null))); break; // D97
                case ManaPaymentRequest mp: Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, mp.PlayerIndex, null))); break;
                default: throw new Exception($"announcement: {eng.Pending.GetType().Name}");
            }
    }
    private static GameEngine Game(ulong seed, (int P, string Id)[] perms, params string[] spells) => BoardOn(DbM(), seed, new[] { 0, 0, 0, 0 }, perms, spells.Concat(new[] { "m_bear", "m_wall", "m_big" }).ToArray());
    /// <summary>The same, with player <paramref name="boss"/>'s commander m_boss put onto the battlefield.</summary>
    private static GameEngine WithBoss(ulong seed, int boss, (int P, string Id)[] perms, params string[] spells)
    {
        var eng = BoardOn(DbM(), seed, new[] { 0, 0, 0, 0 }, perms, spells, Enumerable.Range(0, 4).Select(p => p == boss ? new List<string> { "m_boss" } : new List<string>()).ToList());
        eng.TestMoveObject(eng.State.Objects.Values.Single(o => o.DefinitionId == "m_boss").Id, Zone.Battlefield); return eng;
    }
    private static void Rich(GameEngine eng, int p) { foreach (var c in new[] { ManaColor.White, ManaColor.Green, ManaColor.Colorless }) eng.TestFact(new ManaAddedEvent(0, p, c, 6)); }
    /// <summary>The player casts the card with these choices; its stack id.</summary>
    internal static int CastM(GameEngine eng, int p, string id, int[]? modes, int? gift = null, params int[] targets)
    {
        int h = Put(eng, p, id, Zone.Hand); PassTo(eng, p); Rich(eng, p);
        Say(eng, Start(eng, p, h, -1), modes, gift, targets);
        return eng.Log.OfType<SpellCastEvent>().Last().StackId;
    }
    private static void NoGraveyards(GameEngine eng) { foreach (int c in eng.State.Players.SelectMany(p => p.Graveyard).ToList()) eng.TestMoveObject(c, Zone.Exile); }
    private static int Life(GameEngine eng, int p) => eng.State.Players[p].Life;
    internal static (int, int) PT(GameEngine eng, int id) => (EffectHooks.FullPower(O(eng, id), eng.State, eng.Cards), EffectHooks.FullToughness(O(eng, id), eng.State, eng.Cards));
    internal static bool Has(GameEngine eng, int id, string kw) => EffectHooks.HasKeyword(O(eng, id), kw, eng.State, eng.Cards);
    private static void Fails(Action run, string what) => B1ProtectionTests.Fails(run, what);
    internal static bool Fizzled(GameEngine eng, int sid) => eng.Log.OfType<SpellResolvedEvent>().Any(e => e.StackId == sid && e.Outcome == SpellOutcome.Fizzle);

    // ------------------------------------------------------------------ step 1
    /// <summary>Ruling step 1.1: a field a replacement ability doesn't know, or one put a level too high, is refused by name; the shipped cards still load.</summary>
    [MtgTest]
    public static void Test_Modes_ReplacementFields_UnknownAndMisplacedRefused()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        foreach (var (ability, says) in new[] { (Shield("", top: ",\"bogus\":1"), "unknown field 'bogus' in a replacement ability"), (Shield(",\"bogus\":1"), "'replaces'"), (Shield("", "\"node\":\"preventDamage\",\"amount\":\"all\",\"target\":\"you\",\"bogus\":1"), "'instead'"),
            (Shield("", top: ",\"damageScope\":\"combat\""), "it belongs in 'replaces'") })
        {
            string card = C("x", "Enchantment", ",\"abilities\":[" + ability + "]");
            var d = Load(card);
            Assert.True(!d.Supported && d.UnsupportedReason!.Contains(says, StringComparison.Ordinal), $"{says}: {d.UnsupportedReason}");
            Assert.True(!oracle.Check(card, "0.43").Supported, "the oracle agrees");
        }
        Assert.True(Load(C("x", "Enchantment", ",\"abilities\":[" + Shield(",\"damageScope\":\"combat\"") + "]")).Supported, "damageScope in its place");
    }

    /// <summary>Ruling step 1.2 (609.7, 615.1): a prevention with a source filter stops red damage and lets white through; so does a life floor with one.</summary>
    [MtgTest]
    public static void Test_Modes_PreventionReadsItsSourceFilter()
    {
        foreach (string id in new[] { "m_shield", "m_floor" })
            foreach (bool red in new[] { true, false })
            {
                var eng = Game(61001, new[] { (0, id) }, "m_red", "m_white");
                int before = Life(eng, 0);
                int h = Put(eng, 1, red ? "m_red" : "m_white", Zone.Hand); PassTo(eng, 1);
                Ok(Start(eng, 1, h, -1));
                var ts = (TargetSelectionRequest)eng.Pending!;
                Ok(eng.SubmitDecision(new TargetSelectionResponse(ts.RequestId, 1, ImmutableArray.Create(new Target(TargetType.Player, 0)))));
                Say(eng, SubmitResult.Success(), null, null); Done(eng);
                Assert.Equal(!red ? before - 2 : id == "m_shield" ? before : before - 1, Life(eng, 0), $"{id}, {(red ? "red" : "white")} damage");
            }
    }

    // ------------------------------------------------------------------ loading and text
    [MtgTest]
    public static void Test_Modes_Shapes_LoadPassCheckCardAndSayTheirText()
    {
        foreach (var f in Files)
        {
            string json = FileText(f), text = JsonDocument.Parse(json).RootElement.GetProperty("cards")[0].GetProperty("text").GetString()!;
            string r = CheckCard.RunJson(json); Assert.True(r.Contains("\"pass\"", StringComparison.Ordinal), $"{f}: {r}");
            Console.WriteLine($"  {f}: {Describe.Card(DslLoader.LoadFromJson(json).All.First(), DslLoader.LoadFromJson(json))}");
        }
        string two = CheckCard.RunJson(Doc(Extra[1])); Assert.True(two.Contains("\"pass\"", StringComparison.Ordinal), two);
        string will = CheckCard.RunJson(Doc(Extra[0])); Assert.True(will.Contains("\"pass\"", StringComparison.Ordinal), will);
    }

    [MtgTest]
    public static void Test_Modes_RefusedByName()
    {
        string M(string modes) => C("x", "Instant", Sp("\"modes\":{" + modes + "}"));
        string list = "\"list\":[" + Kill + "," + Shrink + "]", one = "\"least\":1,\"most\":1,";
        foreach (var (card, says) in new[]
        {
            (M(one + list + ",\"repeat\":true"), "700.2d"), (M(one + list + ",\"chosenBy\":\"opponent\""), "700.2e"), (M(one + "\"list\":[" + Kill[..^1] + ",\"cost\":\"{1}\"}," + Shrink + "]"), "700.2h"), (M(one + list + ",\"pawprints\":5"), "pawprint"),
            (M(one + list + ",\"notChosen\":true"), "hasn't been chosen"), (M("\"least\":2,\"most\":1," + list), "least <= most"), (M(one + "\"list\":[" + Kill + "]"), "two or more"), (M(one + list + ",\"mostIf\":{\"most\":2,\"if\":{\"condition\":\"enduringStory\"}}"), "controlsCommander"),
            (C("x", "Instant", Sp("\"gift\":\"fish\"," + Kill[1..^1])), "gift other than a card"), (C("x", "Instant", Sp("\"modes\":{" + one + list + "},\"effects\":[]")), "beside 'modes'"),
            (C("x", "Enchantment", ",\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}},\"modes\":{" + one + "\"list\":[]}}]"), "603.3c"),
            (C("x", "Artifact", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"modes\":{\"least\":1,\"most\":2,\"list\":[{\"effects\":[{\"node\":\"draw\",\"count\":1,\"target\":" + Me + "}]},{\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":" + Me + "}]}]}}]"), "exactly one mode"),
        })
        {
            var d = Load(card); Assert.True(!d.Supported && d.UnsupportedReason!.Contains(says, StringComparison.Ordinal), $"{says}: {(d.Supported ? "supported" : d.UnsupportedReason)}");
        }
        // I13: v0.42 is frozen. Everything this slice added is v0.43 only, for the loader and the manifest oracle alike.
        var oracle = new ManifestOracle(DslCapabilities.ToJson());
        string graveyard = Sp("\"targets\":\"targetCardInGraveyard\",\"effects\":[{\"node\":\"moveZone\",\"destination\":\"exile\",\"target\":{\"of\":\"card\",\"zone\":\"graveyard\",\"mode\":\"target\"}}]"),
            hexproof = Sp("\"targets\":\"none\",\"effects\":" + JsonDocument.Parse(FileText("dawns-truce")).RootElement.GetProperty("cards")[0].GetProperty("spell").GetProperty("effects").GetRawText().Replace(",\"if\":{\"condition\":\"giftPromised\"}", ""));
        var tarrasque = JsonDocument.Parse(FileText("tarrasque")).RootElement.GetProperty("cards")[0].GetProperty("spell").GetProperty("modes").GetProperty("list");
        string equipped = JsonDocument.Parse(FileText("umezawas-jitte")).RootElement.GetProperty("cards")[0].GetProperty("abilities")[1].GetProperty("modes").GetProperty("list")[0].GetProperty("effects").GetRawText();
        foreach (var (card, now, what) in new[] { (Extra[1], true, "modes"), (Extra[0], true, "mostIf"), (C("x", "Instant", graveyard), true, "graveyard card"), (C("x", "Instant", hexproof), false, "hexproof without a gift"),
            (C("x", "Instant", Sp("\"targets\":\"none\",\"effects\":" + tarrasque[0].GetProperty("effects").GetRawText())), true, "the shield"), (C("x", "Instant", Sp("\"targets\":\"targetCreature\",\"effects\":" + tarrasque[1].GetProperty("effects").GetRawText())), true, "all must block"),
            (C("x", "Artifact", ",\"abilities\":[{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"}],\"effects\":" + equipped + "}]"), true, "equipped creature") }
            .Concat(Files.Select(f => (JsonDocument.Parse(FileText(f)).RootElement.GetProperty("cards")[0].GetRawText(), true, f))))
        {
            Assert.True(Load(card).Supported == now && oracle.Check(card, "0.43").Supported == now, $"{what} at 0.43: {Load(card).UnsupportedReason}");
            Assert.True(!Load(card, "0.42").Supported && !oracle.Check(card, "0.42").Supported, $"{what} is refused at 0.42");
        }
    }

    [MtgTest]
    public static void Test_Modes_Mutations_LoaderAgreesWithTheManifestOracle()
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var bad = new List<string>(); int cells = 0;
        string[] words = { "you", "opponent", "self", "destroy", "draw", "damage", "pump", "target", "each", "permanent", "player", "card", "graveyard", "targetCreature", "targetArtifact", "targetCardInGraveyard", "none", "hexproof", "protection", "combat", "giftPromised", "controlsCommander", "hand" };
        foreach (var card in Files.Select(n => JsonDocument.Parse(FileText(n)).RootElement.GetProperty("cards")[0].GetRawText()).Concat(new[] { Extra[0], Extra[1] }))
            foreach (var (mutant, what) in BatchE7aTests.Mutants(card, words).Prepend((card, "whole")))
            {
                cells++;
                var o = oracle.Check(mutant, "0.43"); CardDefinition d;
                try { d = Load(mutant); } catch (Exception ex) { bad.Add($"{what}: the loader throws {ex.GetType().Name}"); continue; }
                if (d.Supported != o.Supported) bad.Add($"{d.Id} {what}: loader {(d.Supported ? "supported" : d.UnsupportedReason)}, oracle {(o.Supported ? "supported" : string.Join(",", o.Causes))}");
            }
        Assert.True(cells > 500 && bad.Count == 0, $"{bad.Count}/{cells} cells disagree:\n  " + string.Join("\n  ", bad.Take(30)));
    }

    // ------------------------------------------------------------------ choosing (601.2b, 700.2)
    /// <summary>700.2a, 601.2c, I15: only modes with a legal target can be chosen; with none the spell isn't offered and is refused; a wrong, doubled or
    /// missing number is refused and the question stays; cancel after modes and targets leaves hand, mana and log as they were.</summary>
    [MtgTest]
    public static void Test_Modes_Choosing()
    {
        var eng = Game(61002, new[] { (1, "m_relic") }, "return_to_nature", "m_dear");
        NoGraveyards(eng); int h = Put(eng, 0, "return_to_nature", Zone.Hand); PassTo(eng, 0); Rich(eng, 0);
        int log = eng.Log.Count; var mana = eng.State.Players[0].Mana;
        Ok(Start(eng, 0, h, -1));
        var q = (ChooseModesRequest)eng.Pending!;
        Assert.Equal("True,True,False", string.Join(",", q.Options.Select(o => o.Legal)), "no card in any graveyard: the third mode can't be chosen");
        Assert.Equal((1, 1), (q.Least, q.Most), "choose one");
        foreach (var wrong in new[] { new int[0], new[] { 0, 1 }, new[] { 1, 1 }, new[] { 2 }, new[] { 7 } })
            Assert.True(!eng.SubmitDecision(new ChooseModesResponse(q.RequestId, 0, wrong.ToImmutableArray())).Ok && ReferenceEquals(eng.Pending, q), $"refused, still asked: [{string.Join(",", wrong)}]");
        Ok(eng.SubmitDecision(new ChooseModesResponse(q.RequestId, 0, ImmutableArray.Create(1))));
        var t = (TargetSelectionRequest)eng.Pending!; Assert.Equal((1, 1), (t.Mode, t.Options.Length), "that mode's target");
        Ok(eng.SubmitDecision(new TargetSelectionResponse(t.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, t.Options[0].Id)))));
        Ok(eng.SubmitDecision(new CancelResponse(eng.Pending!.RequestId, 0)));
        Assert.True(eng.Pending is PriorityActionRequest && eng.State.Players[0].Hand.Contains(h) && eng.State.Players[0].Mana == mana && !eng.Log.Skip(log).Any(e => e is not DecisionLoggedEvent), "cancelled: nothing happened");
        Done(eng);

        eng = Game(61003, Array.Empty<(int, string)>(), "return_to_nature");
        NoGraveyards(eng); h = Put(eng, 0, "return_to_nature", Zone.Hand); PassTo(eng, 0); Rich(eng, 0);
        Assert.True(!((PriorityActionRequest)eng.Pending!).Available.Any(a => a.CardObjectId == h), "no mode can be chosen: not offered");
        var asked = eng.Pending; int logged = eng.Log.Count; var r = Start(eng, 0, h, -1); Assert.True(!r.Ok && ReferenceEquals(asked, eng.Pending) && eng.Log.Count == logged, "refused, and nothing is logged");
        Done(eng);
    }

    /// <summary>700.2, Wizards 2021-07-23: one mode, or both while any commander of anyone's is under your control as the modes are chosen; public on the stack.</summary>
    [MtgTest]
    public static void Test_Modes_BothWithACommander()
    {
        foreach (bool commander in new[] { false, true })
        {
            var perms = new[] { (0, "m_bear"), (1, "m_bear"), (1, "m_bird"), (1, "w_rock") };
            var eng = commander ? WithBoss(61004, 0, perms, "m_will") : Game(61004, perms, "m_will");
            int mine = One(eng, "m_bear", 0), bird = One(eng, "m_bird", 1), rock = One(eng, "w_rock", 1);
            int h = Put(eng, 0, "m_will", Zone.Hand); PassTo(eng, 0);
            Ok(Start(eng, 0, h, -1)); var q = (ChooseModesRequest)eng.Pending!;
            Assert.Equal(commander ? 2 : 1, q.Most, "how many");
            Say(eng, SubmitResult.Success(), commander ? new[] { 1, 0 } : new[] { 0 }, null, rock);
            var top = eng.State.Stack[^1];
            Assert.Equal(commander ? "0,1" : "0", string.Join(",", top.Choices!.Modes!.Value), "in printed order");
            Assert.True(new PlayerSeat(eng, 2).View().Stack[^1].Description!.Split('\n').Length == (commander ? 2 : 1), "every player sees the chosen modes, and only those");
            Done(eng);
            Assert.True(!OnBf(eng, mine) && OnBf(eng, bird) && OnBf(eng, rock) == !commander, "each creature without flying, and the artifact only with both");
        }
        foreach (bool thief in new[] { false, true }) // player 1's commander: only while player 0 controls it
        {
            var eng = WithBoss(61029, 1, thief ? new[] { (0, "c_thief"), (1, "w_rock") } : new[] { (1, "w_rock") }, "m_will");
            int h = Put(eng, 0, "m_will", Zone.Hand); PassTo(eng, 0); Ok(Start(eng, 0, h, -1));
            Assert.Equal(thief ? 2 : 1, ((ChooseModesRequest)eng.Pending!).Most, "a commander, anyone's, that you control"); Say(eng, SubmitResult.Success(), new[] { 0 }, null); Done(eng);
        }
    }

    // ------------------------------------------------------------------ resolution (608.2b-c)
    /// <summary>608.2b (Sorin's Thirst; Cryptic Command 2017-11-17), reading 1: every target, over all modes, illegal: nothing happens, the untargeted mode
    /// included. One still legal (each judged by its own mode): the rest works. 115.3: one creature may be the target of both modes.</summary>
    [MtgTest]
    public static void Test_Modes_IllegalTargets()
    {
        var eng = WithBoss(61005, 0, new[] { (1, "w_rock") }, "m_will");
        int big = One(eng, "m_boss", 0), rock = One(eng, "w_rock", 1);
        int s = CastM(eng, 0, "m_will", new[] { 0, 1 }, null, rock);
        eng.TestMoveObject(rock, Zone.Exile, keepQuestion: true); Done(eng);
        Assert.True(Fizzled(eng, s) && O(eng, big).Damage == 0, "the only target is gone: no damage either");

        eng = Game(61006, new[] { (1, "m_bear"), (1, "m_wall") }, "m_two");
        int bear = One(eng, "m_bear", 1), wall = One(eng, "m_wall", 1);
        CastM(eng, 0, "m_two", new[] { 0, 1 }, null, bear, wall);
        eng.TestMoveObject(bear, Zone.Exile, keepQuestion: true); Done(eng);
        Assert.Equal((-1, 8), PT(eng, wall), "the first mode's target is gone, the second mode still works");

        eng = Game(61007, new[] { (1, "m_wall") }, "m_two"); wall = One(eng, "m_wall", 1);
        int life = Life(eng, 0);
        s = CastM(eng, 0, "m_two", new[] { 1, 2 }, null, wall); Done(eng);
        Assert.True(PT(eng, wall) == (-1, 8) && Life(eng, 0) == life + 3 && !Fizzled(eng, s), "a targeted and an untargeted mode");
        eng = Game(61008, new[] { (1, "m_wall") }, "m_two"); wall = One(eng, "m_wall", 1);
        CastM(eng, 0, "m_two", new[] { 0, 1 }, null, wall, wall); Done(eng);
        Assert.True(!OnBf(eng, wall), "the same creature for both modes (115.3)");
        void First(ModesAblation a) { var e = Game(61006, new[] { (1, "m_bear"), (1, "m_wall") }, "m_two"); e.TestModesAblation = a; int w = One(e, "m_wall", 1); CastM(e, 0, "m_two", new[] { 0, 1 }, null, One(e, "m_bear", 1), w); Done(e); Assert.Equal((-1, 8), PT(e, w), "both modes ran"); }
        First(ModesAblation.None); Fails(() => First(ModesAblation.FirstModeOnly), "a reader that runs one mode");
    }

    /// <summary>700.2c, 608.2b: "one or more": three modes with three kinds of target, each judged by its own mode, a player among them. Ward and "becomes the target" read all
    /// of them from the one flat list.</summary>
    [MtgTest]
    public static void Test_Modes_EachModeItsOwnKindOfTarget()
    {
        void Run(ModesAblation a)
        {
            var eng = Game(61040, new[] { (1, "w_rock"), (1, "m_shield") }, "m_mix"); eng.TestModesAblation = a; int rock = One(eng, "w_rock", 1), ench = One(eng, "m_shield", 1), life = Life(eng, 0);
            int h = Put(eng, 0, "m_mix", Zone.Hand); PassTo(eng, 0); Ok(Start(eng, 0, h, -1)); Ok(eng.SubmitDecision(new ChooseModesResponse(eng.Pending!.RequestId, 0, ImmutableArray.Create(2, 0, 1))));
            foreach (var (mode, t) in new[] { (0, new Target(TargetType.Permanent, rock)), (1, new Target(TargetType.Permanent, ench)), (2, new Target(TargetType.Player, 0)) })
            {
                var q = (TargetSelectionRequest)eng.Pending!; Assert.Equal((int?)mode, q.Mode, "asked in printed order");
                if (mode == 1) Assert.True(!eng.SubmitDecision(new TargetSelectionResponse(q.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, rock)))).Ok, "an artifact isn't a target for the enchantment mode");
                Ok(eng.SubmitDecision(new TargetSelectionResponse(q.RequestId, 0, ImmutableArray.Create(t))));
            }
            Say(eng, SubmitResult.Success(), null, null); Assert.Equal(3, eng.State.Stack[^1].Targets.Length, "one flat list"); Done(eng);
            Assert.True(!OnBf(eng, rock) && !OnBf(eng, ench) && Life(eng, 0) == life - 2, "all three");
        }
        Run(ModesAblation.None); Fails(() => Run(ModesAblation.OneRuleForAll), "every target judged by the first mode's rule");
    }

    /// <summary>I18, 616.1: the first mode pauses on two exile effects for the destroyed creature; the second mode runs after the answer.</summary>
    [MtgTest]
    public static void Test_Modes_PauseInTheFirstMode()
    {
        var eng = Game(61009, new[] { (1, "m_bear"), (3, "w_void"), (3, "w_void2") }, "m_two");
        int life = Life(eng, 0); CastM(eng, 0, "m_two", new[] { 0, 2 }, null, One(eng, "m_bear", 1));
        TestHelpers.AutoAnswerReplacementOrder = false;
        try { Ask(eng); } finally { TestHelpers.AutoAnswerReplacementOrder = true; }
        Assert.True(eng.Pending is ReplacementOrderRequest && Life(eng, 0) == life, "paused in the first mode");
        FuzzTests.ValidateState(eng); Done(eng);
        Assert.Equal(life + 3, Life(eng, 0), "the second mode ran");
    }

    /// <summary>700.2f-g, 707.10: a copy has the same modes; new targets are asked mode by mode, only for its targeted modes; an empty answer keeps that mode's.</summary>
    [MtgTest]
    public static void Test_Modes_Copies()
    {
        void Run(ModesAblation a, string copier)
        {
            var eng = Game(61010, new[] { (1, "m_wall"), (2, "m_wall"), (1, "m_big") }, "m_two", copier); eng.TestModesAblation = a;
            int w1 = One(eng, "m_wall", 1), w2 = One(eng, "m_wall", 2), big = One(eng, "m_big", 1); int life = Life(eng, 0);
            int s = CastM(eng, 0, "m_two", new[] { 1, 2 }, null, w1);
            CastM(eng, 0, copier, null, null, s);
            TestHelpers.AutoAnswerChooseCopyTargets = false;
            try
            {
                Ask(eng);
                if (copier == "w_choose")
                {
                    var q = (ChooseCopyTargetsRequest)eng.Pending!; Assert.Equal((int?)1, q.Mode, "only the targeted mode is asked");
                    Ok(eng.SubmitDecision(new ChooseCopyTargetsResponse(q.RequestId, q.PlayerIndex, ImmutableArray.Create(new Target(TargetType.Permanent, w2)))));
                }
            }
            finally { TestHelpers.AutoAnswerChooseCopyTargets = true; }
            Done(eng);
            Assert.True(PT(eng, w1).Item2 == (copier == "w_same" ? 7 : 8) && PT(eng, w2).Item2 == (copier == "w_same" ? 9 : 8) && Life(eng, 0) == life + 6, $"{copier}: both the spell and its copy did both modes ({PT(eng, w1)}, {PT(eng, w2)}, {Life(eng, 0)})");
        }
        Run(ModesAblation.None, "w_same"); Run(ModesAblation.None, "w_choose");
        Fails(() => Run(ModesAblation.CopyForgets, "w_same"), "a copy that forgets its modes");
    }

    /// <summary>702.21a, 603.2c (the ward leftovers): two modes on one creature with ward {2}: one trigger, unpaid: all countered. Two creatures, one ward paid: two
    /// triggers, the whole spell countered (Bronze Guardian, 2021-04-16).</summary>
    [MtgTest]
    public static void Test_Modes_Ward()
    {
        foreach (bool two in new[] { false, true })
        {
            var eng = Game(61011, two ? new[] { (1, "w_ward"), (2, "w_ward") } : new[] { (1, "w_ward") }, "m_two");
            int a = One(eng, "w_ward", 1), b = two ? One(eng, "w_ward", 2) : a;
            int s = CastM(eng, 0, "m_two", new[] { 0, 1 }, null, a, b);
            Assert.Equal(two ? 2 : 1, eng.Log.OfType<TriggerQueuedEvent>().Count(t => t.Trigger.TriggerName.Contains("ward", StringComparison.OrdinalIgnoreCase)), "one trigger for each creature");
            for (int i = 0; Ask(eng) is { } q; i++) Ok(eng.SubmitDecision(new OptionalEffectResponse(q.RequestId, q.PlayerIndex, two && i == 0)));
            Done(eng);
            Assert.True(OnBf(eng, a) && OnBf(eng, b) && PT(eng, b) == (2, 2) && eng.Log.OfType<SpellResolvedEvent>().Any(e => e.TargetStackId == s && e.Outcome == SpellOutcome.Counter), "the whole spell is countered");
        }
    }

    /// <summary>800.4a: a player leaves at each question of the announcement; the game goes on, and what can still be chosen is asked again.</summary>
    [MtgTest]
    public static void Test_Modes_SomeoneLeavesWhileChoosing()
    {
        foreach (string card in new[] { "m_two", "dawns_truce" })
            for (int at = 0; at < 4; at++)
                for (int leaver = 0; leaver < 3; leaver++)
                {
                    var eng = Game(61012, new[] { (1, "m_bear"), (2, "m_bear") }, card); int h = Put(eng, 0, card, Zone.Hand); PassTo(eng, 0); Rich(eng, 0);
                    Ok(Start(eng, 0, h, -1));
                    for (int i = 0; i < at; i++)
                        Ok(eng.SubmitDecision(eng.Pending switch
                        {
                            ChooseModesRequest m => new ChooseModesResponse(m.RequestId, 0, ImmutableArray.Create(0, 1)), GiftRequest g => new GiftResponse(g.RequestId, 0, 1),
                            TargetSelectionRequest t => new TargetSelectionResponse(t.RequestId, 0, ImmutableArray.Create(new Target(t.Options[0].Type, t.Options[0].Id))),
                            ManaPaymentRequest p => new ManaPaymentResponse(p.RequestId, 0, null), PriorityActionRequest q => new PriorityActionResponse(q.RequestId, q.PlayerIndex, PriorityActionType.Pass), var x => throw new Exception(x?.GetType().Name),
                        }));
                    eng.LeavePlayer(leaver); FuzzTests.ValidateState(eng);
                    var rng = new Random(at * 10 + leaver);
                    if (eng.Pending is ChooseModesRequest or GiftRequest or TargetSelectionRequest or ManaPaymentRequest) Say(eng, SubmitResult.Success(), new[] { 0, 1 }, null);
                    Done(eng);
                }
    }

    // Positions for LeaveForced: every seat leaves at each question.
    private static GameEngine Asked(GameEngine eng, string card) { int h = Put(eng, 0, card, Zone.Hand); PassTo(eng, 0); Rich(eng, 0); Ok(Start(eng, 0, h, -1)); return eng; }
    internal static GameEngine LeaveSetupModes() => Asked(Game(61030, new[] { (1, "m_bear"), (2, "m_bear") }, "m_two"), "m_two");
    internal static GameEngine LeaveSetupModeTarget() { var e = LeaveSetupModes(); Ok(e.SubmitDecision(new ChooseModesResponse(e.Pending!.RequestId, 0, ImmutableArray.Create(0, 1)))); return e; }
    internal static GameEngine LeaveSetupGift() => Asked(Game(61031, Array.Empty<(int, string)>(), "dawns_truce"), "dawns_truce");
    internal static GameEngine LeaveSetupAbilityModes()
    {
        var e = Game(61032, new[] { (0, "umezawas_jitte"), (1, "m_bear") }); int j = One(e, "umezawas_jitte", 0); e.TestSetCounters(j, 1, "charge"); PassTo(e, 0); Ok(Start(e, 0, j, 0)); return e;
    }
    internal static GameEngine LeaveSetupCopy()
    {
        var e = Game(61033, new[] { (1, "m_bear"), (2, "m_wall") }, "m_two", "w_choose"); int s = CastM(e, 0, "m_two", new[] { 0, 1 }, null, One(e, "m_bear", 1), One(e, "m_wall", 2)); CastM(e, 0, "w_choose", null, null, s);
        TestHelpers.AutoAnswerChooseCopyTargets = false; try { Ask(e); } finally { TestHelpers.AutoAnswerChooseCopyTargets = true; }
        if (e.Pending is not ChooseCopyTargetsRequest { Mode: 0 }) throw new Exception("setup: the copy's targets for the first mode, not " + e.Pending?.GetType().Name); return e;
    }

    // ------------------------------------------------------------------ Return to Nature (115.2, 400.7)
    [MtgTest]
    public static void Test_Modes_ReturnToNature()
    {
        for (int mode = 0; mode < 2; mode++) // an artifact enchantment may be hit by either
        {
            var e = Game(61013, new[] { (1, "m_relic") }, "return_to_nature"); int relic = One(e, "m_relic", 1);
            CastM(e, 0, "return_to_nature", new[] { mode }, null, relic); Done(e);
            Assert.True(!OnBf(e, relic) && e.State.Players[1].Graveyard.Any(x => O(e, x).DefinitionId == "m_relic"), "destroyed");
        }
        foreach (string then in new[] { "", "leaves", "comes back" }) // a card in anyone's graveyard; the same card back is another object
        {
            var e = Game(61014, new[] { (2, "m_bear") }, "return_to_nature"); int card = Put(e, 2, "m_bear", Zone.Graveyard);
            int s = CastM(e, 0, "return_to_nature", new[] { 2 }, null, card);
            if (then != "") { e.TestMoveObject(card, Zone.Hand, keepQuestion: true); if (then == "comes back") e.TestMoveObject(e.State.Players[2].Hand.First(x => O(e, x).DefinitionId == "m_bear"), Zone.Graveyard, keepQuestion: true); }
            Done(e);
            Assert.True(then == "" ? e.State.Exile.Any(x => O(e, x).DefinitionId == "m_bear") : Fizzled(e, s) && !e.State.Exile.Any(x => O(e, x).DefinitionId == "m_bear"), $"exiled only if it stayed ({then})");
        }
    }

    // ------------------------------------------------------------------ Umezawa's Jitte (602.2b, 608.2h; Wizards 2005-02-01)
    /// <summary>The +2/+2 goes to the creature equipped as it resolves; not attached: nothing; the Jitte gone: the creature it was last on, if still there. -1/-1
    /// is aimed as it is activated. Two activations in response to each other, two modes.</summary>
    [MtgTest]
    public static void Test_Modes_Jitte()
    {
        (GameEngine, int J, int A, int B) Set(ulong seed, int counters = 2)
        {
            var e = Game(seed, new[] { (0, "umezawas_jitte"), (0, "m_big"), (0, "m_wall") }); int j = One(e, "umezawas_jitte", 0), a = One(e, "m_big", 0), b = One(e, "m_wall", 0);
            PassTo(e, 0); Rich(e, 0); Say(e, Start(e, 0, j, 1), null, null, a); Ask(e); PassTo(e, 0); e.TestSetCounters(j, counters, "charge");
            return (e, j, a, b);
        }
        var (eng, jitte, a, b) = Set(61015);
        Say(eng, Start(eng, 0, jitte, 0), new[] { 0 }, null);
        Assert.Equal(1, NamedCounters.CountOf(O(eng, jitte), "charge"), "one counter paid");
        Say(eng, Start(eng, 0, jitte, 0), new[] { 1 }, null, b); // in response, the other mode
        Assert.Equal((4, 6), PT(eng, a), "nothing yet"); Done(eng);
        Assert.True(PT(eng, a) == (6, 8) && PT(eng, b) == (-1, 8), "+2/+2 to the equipped creature, -1/-1 to the target");

        (eng, jitte, a, b) = Set(61016); // moved in response: the creature equipped on resolution
        Say(eng, Start(eng, 0, jitte, 0), new[] { 0 }, null); eng.TestFact(new AttachedEvent(0, jitte, new Target(TargetType.Permanent, a), new Target(TargetType.Permanent, b), "test", null), keepQuestion: true); Done(eng);
        Assert.True(PT(eng, a) == (4, 6) && PT(eng, b) == (2, 11), "the creature equipped as it resolves");

        foreach (bool creatureStays in new[] { true, false }) // the Jitte leaves in response
        {
            (eng, jitte, a, b) = Set(61017); Say(eng, Start(eng, 0, jitte, 0), new[] { 0 }, null);
            eng.TestMoveObject(jitte, Zone.Graveyard, keepQuestion: true); if (!creatureStays) eng.TestMoveObject(a, Zone.Exile, keepQuestion: true); Done(eng);
            Assert.True(creatureStays ? PT(eng, a) == (6, 8) : !eng.State.ContinuousEffects.Any(c => c.SourceDefId == "umezawas_jitte"), "the creature it was last on, if that creature is there");
        }
        var un = Game(61018, new[] { (0, "umezawas_jitte"), (0, "m_big") }); int u = One(un, "umezawas_jitte", 0); un.TestSetCounters(u, 1, "charge"); PassTo(un, 0);
        int life = Life(un, 0); Say(un, Start(un, 0, u, 0), new[] { 0 }, null); Done(un);
        Assert.True(PT(un, One(un, "m_big", 0)) == (4, 6) && Life(un, 0) == life, "not attached: nothing");
        un = Game(61019, new[] { (0, "umezawas_jitte") }); u = One(un, "umezawas_jitte", 0); un.TestSetCounters(u, 1, "charge"); PassTo(un, 0);
        Ok(Start(un, 0, u, 0)); Assert.Equal("True,False,True", string.Join(",", ((ChooseModesRequest)un.Pending!).Options.Select(o => o.Legal)), "no creature: only -1/-1 can't be chosen");
        Say(un, SubmitResult.Success(), new[] { 2 }, null); Done(un); Assert.Equal(life + 2, Life(un, 0), "2 life");
    }

    // ------------------------------------------------------------------ You Look Upon the Tarrasque
    private static void Attack(GameEngine eng, int attacker, int defender, Func<DeclareBlockersRequest, SubmitResult>? blocks = null)
    {
        LeaveForced.Until(eng, e => e.Pending is DeclareAttackersRequest);
        var da = (DeclareAttackersRequest)eng.Pending!;
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(da.RequestId, da.PlayerIndex, ImmutableArray.Create(new AttackAssignment(attacker, defender)))));
        if (blocks == null) { LeaveForced.Until(eng, e => e.State.Step == TurnStep.End); return; }
        LeaveForced.Until(eng, e => e.Pending is DeclareBlockersRequest);
        Ok(blocks((DeclareBlockersRequest)eng.Pending!));
    }
    /// <summary>615.1a, 611.2c: all combat damage to you and to creatures you control when it would be dealt: a creature that came later is covered, one you no
    /// longer control isn't; other damage gets through; the shield is never used up.</summary>
    [MtgTest]
    public static void Test_Modes_Tarrasque_PreventsCombatDamage()
    {
        void Run(ModesAblation ab)
        {
            var eng = Game(61020, new[] { (1, "m_bear"), (0, "m_big") }, "you_look_upon_the_tarrasque", "m_red"); eng.TestModesAblation = ab; int big = One(eng, "m_big", 0);
            CastM(eng, 1, "you_look_upon_the_tarrasque", new[] { 0 }); Ask(eng);
            int later = Put(eng, 1, "m_bear"); // came under p1's control after it resolved
            Attack(eng, big, 1, q => eng.SubmitDecision(new DeclareBlockersResponse(q.RequestId, 1, ImmutableArray.Create(new BlockAssignment(later, big)))));
            Done(eng); LeaveForced.Until(eng, e => e.State.Step == TurnStep.End);
            Assert.True(OnBf(eng, later) && O(eng, big).Damage == 2, "the later creature is protected and still deals its own damage");
        }
        Run(ModesAblation.None); Fails(() => Run(ModesAblation.LockedShield), "a group locked as the spell resolves");
        var e2 = Game(61021, new[] { (0, "m_big") }, "you_look_upon_the_tarrasque", "m_red"); int life = Life(e2, 1);
        CastM(e2, 1, "you_look_upon_the_tarrasque", new[] { 0 }); Ask(e2);
        int h = Put(e2, 0, "m_red", Zone.Hand); PassTo(e2, 0); Ok(Start(e2, 0, h, -1)); var ts = (TargetSelectionRequest)e2.Pending!;
        Ok(e2.SubmitDecision(new TargetSelectionResponse(ts.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Player, 1))))); Say(e2, SubmitResult.Success(), null, null); Ask(e2);
        Assert.Equal(life - 2, Life(e2, 1), "a spell's damage gets through");
        Attack(e2, One(e2, "m_big", 0), 1); Assert.Equal(life - 2, Life(e2, 1), "combat damage to you doesn't"); Done(e2);
        Assert.True(e2.Log.OfType<DamageDealtEvent>().All(d => !d.IsCombat || d.Amount == 0), "all of it was prevented");
    }

    /// <summary>509.1c, 611.2c: every creature of an opponent that can block it must, also one that came later; not a tapped one. Nine of them: exact, and no
    /// approximation is noted; with menace too; with menace and one able blocker nobody must.</summary>
    [MtgTest]
    public static void Test_Modes_Tarrasque_AllMustBlock()
    {
        foreach (string attacker in new[] { "m_big", "m_menace", "m_dragon" }) // the dragon flies: no wall can block it
            foreach (int n in new[] { 1, 3, 9 })
            {
                var eng = Game(61022, Enumerable.Repeat((1, "m_wall"), n - 1).Append((1, "m_bear")).Append((1, "m_shy")).Append((0, attacker)).ToArray(), "you_look_upon_the_tarrasque"); int big = One(eng, attacker, 0), tapped = One(eng, "m_bear", 1);
                CastM(eng, 0, "you_look_upon_the_tarrasque", new[] { 1 }, null, big); Ask(eng);
                Assert.True(Has(eng, big, Keywords.Indestructible) && PT(eng, big).Item1 == (attacker == "m_menace" ? 8 : 9), "+5/+5 and indestructible");
                eng.TestFact(new ObjectTappedEvent(0, tapped, true)); Put(eng, 1, "m_wall"); // one tapped, one that can't block, one more that came later: still n able to block
                int able = n, must = attacker == "m_dragon" || attacker == "m_menace" && able < 2 ? 0 : able;
                if (must == 0) { Attack(eng, big, 1); Assert.True(!eng.Log.OfType<BlockersDeclaredEvent>().Last().Assignments.Any(), "no legal block, so nobody must"); Done(eng); continue; }
                Attack(eng, big, 1, q =>
                {
                    Assert.Equal(must, q.MustObey, $"{attacker}, {able} able"); int log = eng.Log.Count;
                    Assert.True(!eng.SubmitDecision(new DeclareBlockersResponse(q.RequestId, 1, q.Suggested!.Value.RemoveAt(0))).Ok, "one fewer is refused");
                    var r = eng.SubmitDecision(new DeclareBlockersResponse(q.RequestId, 1, q.Suggested!.Value));
                    Assert.True(!eng.Log.Skip(log).OfType<DecisionLoggedEvent>().Any(d => d.Note != null), "exact: no approximation is noted"); return r;
                });
                Done(eng);
            }
        void Later(ModesAblation a)
        {
            var eng = Game(61023, new[] { (0, "m_big") }, "you_look_upon_the_tarrasque"); eng.TestModesAblation = a; int big = One(eng, "m_big", 0);
            CastM(eng, 0, "you_look_upon_the_tarrasque", new[] { 1 }, null, big); Ask(eng); Put(eng, 2, "m_wall");
            Attack(eng, big, 2, q => { Assert.Equal(1, q.MustObey, "the later creature must block"); return eng.SubmitDecision(new DeclareBlockersResponse(q.RequestId, 2, q.Suggested!.Value)); }); Done(eng);
        }
        Later(ModesAblation.None); Fails(() => Later(ModesAblation.BlockersLocked), "blockers locked as the spell resolves");
    }

    /// <summary>D78: with two such attackers, one with menace, over the exact search's limit, the greedy answer may miss the maximum and is noted.</summary>
    [MtgTest]
    public static void Test_Modes_Tarrasque_TwoAttackers_GreedyIsNoted()
    {
        var eng = Game(61034, Enumerable.Repeat((1, "m_wall"), 5).Append((0, "m_big")).Append((0, "m_menace")).ToArray(), "you_look_upon_the_tarrasque"); int a = One(eng, "m_big", 0), b = One(eng, "m_menace", 0);
        foreach (int x in new[] { a, b }) { CastM(eng, 0, "you_look_upon_the_tarrasque", new[] { 1 }, null, x); Ask(eng); }
        LeaveForced.Until(eng, e => e.Pending is DeclareAttackersRequest); var da = (DeclareAttackersRequest)eng.Pending!;
        Ok(eng.SubmitDecision(new DeclareAttackersResponse(da.RequestId, 0, ImmutableArray.Create(new AttackAssignment(a, 1), new AttackAssignment(b, 1)))));
        LeaveForced.Until(eng, e => e.Pending is DeclareBlockersRequest); var q = (DeclareBlockersRequest)eng.Pending!;
        Assert.Equal(5, q.MustObey, "each wall obeys one of the two"); Ok(eng.SubmitDecision(new DeclareBlockersResponse(q.RequestId, 1, q.Suggested!.Value)));
        Assert.True(eng.Log.OfType<DecisionLoggedEvent>().Last(e => e.Request is DeclareBlockersRequest).Note?.Contains("greedy", StringComparison.Ordinal) == true, "noted"); Done(eng);
    }

    /// <summary>611.2c: a creature you no longer control isn't protected by "creatures you control".</summary>
    [MtgTest]
    public static void Test_Modes_Tarrasque_ACreatureYouLostIsNotProtected()
    {
        var eng = Game(61035, new[] { (1, "m_bear"), (0, "m_big"), (2, "m_steal") }, "you_look_upon_the_tarrasque"); int bear = One(eng, "m_bear", 1), big = One(eng, "m_big", 0);
        CastM(eng, 1, "you_look_upon_the_tarrasque", new[] { 0 }); Ask(eng);
        PassTo(eng, 2); Say(eng, Start(eng, 2, One(eng, "m_steal", 2), 0), null, null, bear); Ask(eng);
        Attack(eng, big, 2, q => eng.SubmitDecision(new DeclareBlockersResponse(q.RequestId, 2, ImmutableArray.Create(new BlockAssignment(bear, big)))));
        Done(eng); LeaveForced.Until(eng, e => e.State.Step == TurnStep.End); Assert.True(!OnBf(eng, bear), "it takes the damage and dies");
    }

    /// <summary>Jitte's trigger (played on 0.3.58 already): two counters for combat damage, four with double strike.</summary>
    [MtgTest]
    public static void Test_Modes_Jitte_Counters()
    {
        foreach (var (who, n) in new[] { ("m_big", 2), ("m_twice", 4) })
        {
            var e = Game(61036, new[] { (0, "umezawas_jitte"), (0, who) }); int j = One(e, "umezawas_jitte", 0), c = One(e, who, 0);
            PassTo(e, 0); Rich(e, 0); Say(e, Start(e, 0, j, 1), null, null, c); Ask(e);
            Attack(e, c, 1); Done(e); Assert.Equal(n, NamedCounters.CountOf(O(e, j), "charge"), who);
        }
    }

    // ------------------------------------------------------------------ Dawn's Truce (702.174, 702.11c, 611.2c; Wizards 2024-07-26)
    [MtgTest]
    public static void Test_Modes_DawnsTruce()
    {
        foreach (bool gift in new[] { true, false })
        {
            var eng = Game(61024, new[] { (0, "m_bear"), (0, "w_rock") }, "dawns_truce", "m_kill", "m_red", "m_lose"); int bear = One(eng, "m_bear", 0), rock = One(eng, "w_rock", 0);
            int hand = eng.State.Players[2].Hand.Length, life = Life(eng, 0);
            int kill = CastM(eng, 1, "m_kill", null, null, bear); // the main use: what already targets you or your permanent does nothing
            int h = Put(eng, 1, "m_red", Zone.Hand); PassTo(eng, 1); Ok(Start(eng, 1, h, -1)); var ts = (TargetSelectionRequest)eng.Pending!;
            Ok(eng.SubmitDecision(new TargetSelectionResponse(ts.RequestId, 1, ImmutableArray.Create(new Target(TargetType.Player, 0))))); Say(eng, SubmitResult.Success(), null, null); int red = eng.State.Stack[^1].StackId;
            int s = CastM(eng, 0, "dawns_truce", null, gift ? 2 : null);
            Assert.Equal(gift, eng.State.Stack[^1].Choices?.GiftTo == 2, "remembered on the stack"); Done(eng);
            Assert.True(Fizzled(eng, kill) && Fizzled(eng, red) && OnBf(eng, bear) && Life(eng, 0) == life, "both spells find their target illegal (608.2b)");
            Assert.Equal(hand + (gift ? 1 : 0), eng.State.Players[2].Hand.Length, "the promised card");
            Assert.True(Has(eng, bear, Keywords.Hexproof) && Has(eng, rock, Keywords.Hexproof) && Has(eng, rock, Keywords.Indestructible) == gift, "hexproof; indestructible only if promised");
            if (gift) Assert.True(eng.Log.OfType<CardDrawnEvent>().Last().Seq < eng.Log.OfType<PlayerHexproofEvent>().First().Seq, "the gift comes first (702.174j)");
            int late = Put(eng, 0, "m_big"); Assert.True(!Has(eng, late, Keywords.Hexproof), "a later permanent gets nothing (611.2c)");
            bool Can(int p) { int c = Put(eng, p, "m_lose", Zone.Hand); PassTo(eng, p); Ok(Start(eng, p, c, -1)); var q = (TargetSelectionRequest)eng.Pending!; bool can = q.Options.Any(o => o.Id == 0);
                bool said = eng.SubmitDecision(new TargetSelectionResponse(q.RequestId, p, ImmutableArray.Create(new Target(TargetType.Player, 0)))).Ok; Assert.Equal(can, said, "offered and accepted agree"); if (eng.Pending is TargetSelectionRequest x) Ok(eng.SubmitDecision(new CancelResponse(x.RequestId, p))); else Say(eng, SubmitResult.Success(), null, null); return can; }
            Assert.True(!Can(1) && Can(0), "opponents can't target you, you can"); Done(eng);
            LeaveForced.Until(eng, e => e.State.ActivePlayer == 1); Assert.True(!eng.State.Players[0].HexproofThisTurn && !Has(eng, bear, Keywords.Hexproof), "until end of turn");
        }
    }

    /// <summary>601.2b, I15: the gift beside another cost: asked before it is paid; cancelling at the gift or after it leaves no trace. An opponent other than a
    /// living one is refused.</summary>
    [MtgTest]
    public static void Test_Modes_Gift_WithAnotherCostAndCancelled()
    {
        foreach (bool answered in new[] { false, true })
        {
            var e = Asked(Game(61037, new[] { (0, "m_bear") }, "m_costly"), "m_costly"); int hand = e.State.Players[0].Hand.Length, log = e.Log.Count;
            var g = (GiftRequest)e.Pending!; Assert.Equal("1,2,3", string.Join(",", g.Opponents), "who may be promised");
            foreach (int wrong in new[] { 0, 4, -1 }) Assert.True(!e.SubmitDecision(new GiftResponse(g.RequestId, 0, wrong)).Ok && ReferenceEquals(g, e.Pending), "refused, still asked");
            if (answered) Ok(e.SubmitDecision(new GiftResponse(g.RequestId, 0, 1)));
            Ok(e.SubmitDecision(new CancelResponse(e.Pending!.RequestId, 0)));
            Assert.True(e.Pending is PriorityActionRequest && e.State.Players[0].Hand.Length == hand && !e.Log.Skip(log).Any(x => x is not DecisionLoggedEvent), "no trace"); Done(e);
        }
        var eng = Game(61038, new[] { (0, "m_bear") }, "m_costly"); int life = Life(eng, 0), n = eng.State.Players[3].Hand.Length;
        eng = Asked(eng, "m_costly"); int hand0 = eng.State.Players[0].Hand.Length; Ok(eng.SubmitDecision(new GiftResponse(eng.Pending!.RequestId, 0, 3)));
        Say(eng, SubmitResult.Success(), null, null);
        Assert.True(eng.State.Players[0].Hand.Length == hand0 - 2 && eng.State.Stack.Length == 1, "the spell left the hand and a card was discarded"); Done(eng);
        Assert.True(Life(eng, 0) == life + 3 && eng.State.Players[3].Hand.Length == n + 1, "both");
    }

    /// <summary>601.2b, 702.174j, 707.10: a gift on a spell with modes: modes first, then the gift; the draw comes before the mode; the copy has both; the only target
    /// gone: no card either.</summary>
    [MtgTest]
    public static void Test_Modes_Gift_OnASpellWithModes()
    {
        foreach (bool gone in new[] { false, true })
        {
            var eng = Game(61041, new[] { (1, "m_bear") }, "m_giftmode", "w_same"); int bear = One(eng, "m_bear", 1), n = eng.State.Players[2].Hand.Length;
            int s = CastM(eng, 0, "m_giftmode", new[] { 0 }, 2, bear);
            if (gone) eng.TestMoveObject(bear, Zone.Exile, keepQuestion: true); Done(eng);
            Assert.True(!OnBf(eng, bear) && Fizzled(eng, s) == gone && eng.State.Players[2].Hand.Length == n + (gone ? 0 : 1), "the gift, unless the spell does nothing");
        }
        var e = Game(61042, Array.Empty<(int, string)>(), "m_giftmode", "w_same"); int life = Life(e, 0), hand = e.State.Players[2].Hand.Length;
        CastM(e, 0, "w_same", null, null, CastM(e, 0, "m_giftmode", new[] { 1 }, 2)); Done(e);
        Assert.True(Life(e, 0) == life + 6 && e.State.Players[2].Hand.Length == hand + 2, "the copy has the mode and the promise");
    }

    /// <summary>615.7, 616.1: two shields over the same damage: one prevents it all, nothing is left for the other, and neither is used up.</summary>
    [MtgTest]
    public static void Test_Modes_Tarrasque_TwoShields()
    {
        var eng = Game(61043, new[] { (0, "m_big") }, "you_look_upon_the_tarrasque"); int life = Life(eng, 1);
        for (int i = 0; i < 2; i++) { CastM(eng, 1, "you_look_upon_the_tarrasque", new[] { 0 }); Ask(eng); }
        Attack(eng, One(eng, "m_big", 0), 1); Done(eng);
        Assert.True(Life(eng, 1) == life && eng.State.ReplacementEffects.Count(r => r.SourceDefId == "you_look_upon_the_tarrasque") == 2, "prevented, both still there");
    }

    /// <summary>608.2b, 702.11c: an ability already on the stack finds its target illegal as well. The choices survive the log's JSON.</summary>
    [MtgTest]
    public static void Test_Modes_DawnsTruce_AgainstAnAbility_AndJson()
    {
        var eng = Game(61039, new[] { (0, "w_bear"), (1, "w_gun") }, "dawns_truce", "m_two"); int bear = One(eng, "w_bear", 0);
        PassTo(eng, 1); Say(eng, Start(eng, 1, One(eng, "w_gun", 1), 0), null, null, bear); int gun = eng.State.Stack[^1].StackId;
        CastM(eng, 0, "dawns_truce", null, 2);
        var back = GameEngine.RebuildFromLog(GameSerialization.LogFromJson(GameSerialization.LogToJson(eng.Log.ToList())));
        Assert.True(back.Stack[^1].Choices?.GiftTo == 2 && GameSerialization.StatesEqual(eng.State, back) && GameSerialization.StatesEqual(eng.State, GameSerialization.SnapshotFromJson(GameSerialization.SnapshotToJson(eng.State))), "the gift in JSON");
        Done(eng); Assert.True(OnBf(eng, bear) && Fizzled(eng, gun), "the ability does nothing");
        CastM(eng, 1, "m_two", new[] { 1, 2 }, null, Put(eng, 1, "m_bear"));
        back = GameEngine.RebuildFromLog(GameSerialization.LogFromJson(GameSerialization.LogToJson(eng.Log.ToList())));
        Assert.True(back.Stack[^1].Choices!.ModeTargets!.Value.Length == 2 && GameSerialization.StatesEqual(eng.State, back), "the modes in JSON"); Done(eng);
    }

    /// <summary>702.174e, k (Wizards 2024-07-26; reading 3): countered: no card, nothing else. Copied: promised to the same opponent. The opponent left first: nobody
    /// draws, and the gift was still promised.</summary>
    [MtgTest]
    public static void Test_Modes_DawnsTruce_CounteredCopiedLeft()
    {
        var eng = Game(61025, new[] { (0, "m_bear") }, "dawns_truce", "m_counter", "w_same"); int bear = One(eng, "m_bear", 0), hand = eng.State.Players[2].Hand.Length;
        int s = CastM(eng, 0, "dawns_truce", null, 2); CastM(eng, 1, "m_counter", null, null, s); Done(eng);
        Assert.True(eng.State.Players[2].Hand.Length == hand && !Has(eng, bear, Keywords.Hexproof) && !eng.State.Players[0].HexproofThisTurn, "countered: nothing");
        void Copy(ModesAblation a)
        {
            var e = Game(61026, new[] { (0, "m_bear"), (1, "m_big") }, "dawns_truce", "w_same"); e.TestModesAblation = a; int n = e.State.Players[2].Hand.Length, big = One(e, "m_big", 1);
            int t = CastM(e, 0, "dawns_truce", null, 2); CastM(e, 1, "w_same", null, null, t); Done(e);
            Assert.True(e.State.Players[2].Hand.Length == n + 2 && Has(e, big, Keywords.Indestructible), "the copy promised the same opponent, for its own controller");
        }
        Copy(ModesAblation.None); Fails(() => Copy(ModesAblation.CopyForgets), "a copy that forgets the promise");
        eng = Game(61027, new[] { (0, "m_bear") }, "dawns_truce"); bear = One(eng, "m_bear", 0); CastM(eng, 0, "dawns_truce", null, 2);
        int drawn = eng.Log.OfType<CardDrawnEvent>().Count(); eng.LeavePlayer(2); Done(eng);
        Assert.True(Has(eng, bear, Keywords.Indestructible) && eng.Log.OfType<CardDrawnEvent>().Count() == drawn, "the promise stands, nobody draws");
        void Order(ModesAblation a) { var e = Game(61028, Array.Empty<(int, string)>(), "dawns_truce"); e.TestModesAblation = a; CastM(e, 0, "dawns_truce", null, 1); Done(e); Assert.True(e.Log.OfType<CardDrawnEvent>().Last().Seq < e.Log.OfType<PlayerHexproofEvent>().First().Seq, "the gift comes first"); }
        Order(ModesAblation.None); Fails(() => Order(ModesAblation.GiftLast), "a gift given last");
    }

    // ------------------------------------------------------------------ the modes review's probes (0.3.62)
    /// <summary>509.1c: "this turn" covers every declare blockers step, a second combat phase too.</summary>
    [MtgTest]
    public static void Test_Modes_Tarrasque_SecondCombatPhase()
    {
        var eng = Game(71002, new[] { (0, "m_big"), (1, "m_wall"), (1, "m_wall") }, "you_look_upon_the_tarrasque"); int big = One(eng, "m_big", 0);
        CastM(eng, 0, "you_look_upon_the_tarrasque", new[] { 1 }, null, big); Ask(eng); eng.TestFact(new ExtraPhaseAddedEvent(0, 0));
        foreach (int walls in new[] { 2, 1 }) // the first combat kills one
        {
            LeaveForced.Until(eng, x => x.Pending is DeclareAttackersRequest); var da = (DeclareAttackersRequest)eng.Pending!;
            Ok(eng.SubmitDecision(new DeclareAttackersResponse(da.RequestId, 0, ImmutableArray.Create(new AttackAssignment(big, 1)))));
            LeaveForced.Until(eng, x => x.Pending is DeclareBlockersRequest); var q = (DeclareBlockersRequest)eng.Pending!;
            Assert.Equal(walls, q.MustObey, "every wall left must block");
            Ok(eng.SubmitDecision(new DeclareBlockersResponse(q.RequestId, 1, q.Suggested!.Value)));
            LeaveForced.Until(eng, x => x.State.Step != TurnStep.DeclareBlockers || x.Pending is DeclareAttackersRequest); eng.TestFact(new ObjectTappedEvent(0, big, false));
        }
        Done(eng);
    }

    /// <summary>608.2h (Wizards 2005-02-01): the Jitte is moved, then destroyed, with two +2/+2 abilities waiting: both go to the creature it was last on.</summary>
    [MtgTest]
    public static void Test_Modes_Jitte_MovedThenDestroyed()
    {
        var eng = Game(71001, new[] { (0, "umezawas_jitte"), (0, "m_big"), (0, "m_wall") }); int j = One(eng, "umezawas_jitte", 0), a = One(eng, "m_big", 0), b = One(eng, "m_wall", 0);
        PassTo(eng, 0); Rich(eng, 0); Say(eng, Start(eng, 0, j, 1), null, null, a); Ask(eng); PassTo(eng, 0); eng.TestSetCounters(j, 2, "charge");
        for (int i = 0; i < 2; i++) Say(eng, Start(eng, 0, j, 0), new[] { 0 }, null);
        eng.TestFact(new AttachedEvent(0, j, new Target(TargetType.Permanent, a), new Target(TargetType.Permanent, b), "test", null), keepQuestion: true);
        eng.TestMoveObject(j, Zone.Graveyard, keepQuestion: true); Done(eng);
        Assert.True(PT(eng, a) == (4, 6) && PT(eng, b) == (4, 13), "the creature it was last on");
    }

    /// <summary>800.4a, 707.10c: new targets for a copy with two targeted modes; the player with the only target for the first mode leaves: the first mode keeps
    /// its target, the second is still asked.</summary>
    [MtgTest]
    public static void Test_Modes_Copy_TargetsOfTheFirstModeLeave_SecondStillAsked()
    {
        var eng = Game(71004, new[] { (1, "w_rock"), (2, "m_wall") }, "m_mix", "w_choose"); int rock = One(eng, "w_rock", 1);
        int s = CastM(eng, 0, "m_mix", new[] { 0, 2 }, null, rock, 0); CastM(eng, 0, "w_choose", null, null, s);
        TestHelpers.AutoAnswerChooseCopyTargets = false;
        try
        {
            Ask(eng); Assert.Equal((int?)0, ((ChooseCopyTargetsRequest)eng.Pending!).Mode, "the first mode's targets"); eng.LeavePlayer(1); FuzzTests.ValidateState(eng);
            Assert.True(eng.Pending is ChooseCopyTargetsRequest { Mode: 2 }, "the damage mode still has targets, not " + eng.Pending?.GetType().Name);
        }
        finally { TestHelpers.AutoAnswerChooseCopyTargets = true; }
        Done(eng);
    }

    /// <summary>800.4a, 601.2b, 700.2a: a player leaves during the announcement: the modes are asked again as they can be chosen now, the gift with the opponents
    /// still there; the promised opponent leaves before the cast is finished: the cast goes back, nothing paid.</summary>
    [MtgTest]
    public static void Test_Modes_LeaveWhileChoosing_AsksWhatIsStillPossible()
    {
        var eng = Asked(Game(71006, new[] { (1, "m_relic") }, "return_to_nature"), "return_to_nature");
        Assert.True(((ChooseModesRequest)eng.Pending!).Options[0].Legal, "p1's artifact"); eng.LeavePlayer(1); FuzzTests.ValidateState(eng);
        Assert.True(eng.Pending is ChooseModesRequest m ? !m.Options[0].Legal && !m.Options[1].Legal : eng.Pending is PriorityActionRequest, "no artifact or enchantment is left to destroy");
        if (eng.Pending is ChooseModesRequest c) Ok(eng.SubmitDecision(new CancelResponse(c.RequestId, 0))); Done(eng);

        eng = Asked(Game(71007, new[] { (0, "m_bear") }, "dawns_truce"), "dawns_truce"); eng.LeavePlayer(2); FuzzTests.ValidateState(eng);
        Assert.Equal("1,3", string.Join(",", ((GiftRequest)eng.Pending!).Opponents), "who can still be promised");
        int hand = eng.State.Players[0].Hand.Length; var mana = eng.State.Players[0].Mana; Ok(eng.SubmitDecision(new GiftResponse(eng.Pending!.RequestId, 0, 1)));
        Assert.True(eng.Pending is ManaPaymentRequest, "to be paid"); eng.LeavePlayer(1); FuzzTests.ValidateState(eng);
        Assert.True(eng.Pending is PriorityActionRequest && eng.State.Stack.IsEmpty && eng.State.Players[0].Hand.Length == hand && eng.State.Players[0].Mana == mana, "the cast goes back"); Done(eng);
    }
}
