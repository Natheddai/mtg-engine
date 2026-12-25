using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;
using static MtgEngine.Tests.AuraTests;
using static MtgEngine.Tests.CastFreeTests;
using Top = MtgEngine.GameEngine.LibraryTopAblation;

namespace MtgEngine.Tests;

/// <summary>The top card of a library, seen and cast from there (D110; ruling ENGINE-2026-12-25-hidden-cards, rows 1 and 2): Mystic Forge. [wotc 2019-07-12]. "h_" cards are made up. Every scenario ends
/// with Finish: ValidateState and replay from the log.</summary>
public static class LibraryTopTests
{
    internal const string Forge = "mystic_forge", Bridge = "mosswort_bridge";
    private static string Costs(string card, string cost) => card.Replace("\"manaCost\":\"{0}\"", "\"manaCost\":\"" + cost + "\"", StringComparison.Ordinal);
    private static string Creature(string id, string cost, int power, string more = "") => Costs(C(id, "Creature", ",\"power\":" + power + ",\"toughness\":5" + more), cost);
    private static string Adventure(string id, string cost, string types, string half) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":" + types + ",\"layout\":\"adventure\",\"power\":1,\"toughness\":1,\"abilities\":[],\"adventure\":{\"name\":\"Half of "
        + id + "\",\"manaCost\":\"" + half + "\",\"types\":[\"Sorcery\"],\"subtypes\":[\"Adventure\"],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"gainLife\",\"amount\":3,\"target\":" + You + "}]}}}";
    private static CardDatabase? _db;
    internal static CardDatabase Db4()
    {
        if (_db != null) return _db;
        var all = CastFreeTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        string forge = Real("hidden-mystic-forge"), sac = ",{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"},{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],\"effects\":[{\"node\":\"addMana\",\"color\":\"C\",\"amount\":1,\"target\":" + You + "}]}],\"colorIdentity\"";
        foreach (var d in new[] { "{\"schemaVersion\":\"0.46\",\"cards\":[" + string.Join(",", new[]
        {
            forge, Real("hidden-mosswort-bridge"), forge.Replace("\"mystic_forge\"", "\"h_forge\"").Replace("Mystic Forge", "h_forge").Replace(F("oracleId", forge), "h_forge").Replace("],\"colorIdentity\"", sac), // a Forge that can be sacrificed for {C}
            Costs(C("h_red_artifact", "Artifact", ""), "{R}"), Creature("h_red", "{R}", 2), Creature("h_plain", "{1}", 2), Creature("h_five", "{4}{G}", 5), Creature("h_four", "{3}{G}", 4), Creature("h_minus", "{G}", -1),
            C("h_artifact_land", "Artifact", "").Replace("\"types\":[\"Artifact\"]", "\"types\":[\"Artifact\",\"Land\"]").Replace("\"manaCost\":\"{0}\",", ""), C("h_land", "Land", "").Replace("\"manaCost\":\"{0}\",", ""),
            Adventure("h_half", "{G}", "[\"Creature\"]", "{1}"), Adventure("h_whole", "{1}", "[\"Creature\"]", "{G}"), Costs(C("h_shot", "Instant", ",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"damage\",\"amount\":1,\"target\":{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]}}]}"), "{1}"),
            Costs(C("h_x", "Creature", ",\"power\":1,\"toughness\":1"), "{X}{G}"),
        }) + "]}" }.SelectMany(j => DslLoader.LoadFromJson(j).All)) { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }
    private static string F(string f, string card) => JsonDocument.Parse(card).RootElement.GetProperty(f).GetString()!;
    internal static GameEngine Table(string mine, string hand = "", string theirs = "", string top = "", int players = 2) => Game(mine, hand, theirs, top, players, Db4());
    internal static int Library0(GameEngine eng, int p = 0) => eng.State.Players[p].Library[0];
    internal static string? Seen(GameEngine eng, int p = 0) => eng.ViewFor(p).Self.LibraryTop?.DefinitionId;
    internal static string Offered(GameEngine eng, int id) => string.Join(" ", ((PriorityActionRequest)eng.Pending!).Available.Where(a => a.CardObjectId == id).Select(a => a.Type + ":" + a.DefinitionId));
    internal static SubmitResult Do(GameEngine eng, PriorityActionType what, int id, int index = 0) => eng.SubmitDecision(new PriorityActionResponse(eng.Pending!.RequestId, eng.Pending.PlayerIndex, what, id, index));
    internal static void Pool(GameEngine eng, params (ManaColor C, int N)[] mana) { foreach (var (c, n) in mana) eng.TestFact(new ManaAddedEvent(0, 0, c, n)); }
    /// <summary>The questions of a payment: the Forge that can be sacrificed makes the mana.</summary>
    private static void Pay(GameEngine eng)
    {
        for (int i = 0; i < 6; i++)
            if (eng.Pending is ManaSourcesRequest m) ActivatedAbilityTests.Must(eng.SubmitDecision(new ManaSourcesResponse(m.RequestId, 0, ImmutableArray.Create(m.Options.ToList().FindIndex(o => O(eng, o.ObjectId).DefinitionId == "h_forge")))), "the source");
            else if (eng.Pending is ManaPaymentRequest p) ActivatedAbilityTests.Must(eng.SubmitDecision(new ManaPaymentResponse(p.RequestId, 0, null)), "the payment"); else return;
    }
    internal static void Finish(GameEngine eng) => CostModifierTests.Finish(eng);
    internal static void With(Top a, Action run, string what) { GameEngine.TestLibraryTopAblation = a; try { B1ProtectionTests.Fails(run, what); } finally { GameEngine.TestLibraryTopAblation = Top.None; } }

    [MtgTest]
    public static void Test_Forge_LoadsAndSays()
        => CombatCards.LoadsAndSays("hidden-mystic-forge", "You may look at the top card of your library any time.\nYou may cast artifact spells and colorless spells from the top of your library.\n{T}, Pay 1 life: Exile the top card of your library.");

    /// <summary>601.3, 716.3a: an artifact spell or one without colours, each half of an Adventure by its own characteristics, never a land. Ablation: every card.</summary>
    [MtgTest]
    public static void Test_Forge_WhatMayBeCast()
    {
        void Run()
        {
            foreach (var (top, want) in new[] { ("c_any", "CastSpell:c_any"), ("h_red_artifact", "CastSpell:h_red_artifact"), ("h_plain", "CastSpell:h_plain"), ("h_red", ""), ("h_artifact_land", ""), ("h_land", ""), ("h_five", ""), ("h_whole", "CastSpell:h_whole"), ("h_half", "CastAdventure:h_half_adventure") })
            {
                var eng = Table(Forge, "", "", top); int id = Library0(eng); Assert.Equal(top, Seen(eng), "its player sees it");
                string got = Offered(eng, id); if (top == "h_half") Assert.True(got.StartsWith("CastAdventure:", StringComparison.Ordinal) && !got.Contains("CastSpell", StringComparison.Ordinal), $"the colourless half only: {got}"); else Assert.Equal(want, got, top);
                if (want == "") foreach (var t in new[] { PriorityActionType.CastSpell, PriorityActionType.PlayLand }) Assert.True(!Do(eng, t, id).Ok, $"{top}: {t} refused");
                Finish(eng);
            }
        }
        Run(); With(Top.AnyCard, Run, "every card may be cast");
    }

    /// <summary>All costs are paid, and the card's own timing holds. Then the next card shows.</summary>
    [MtgTest]
    public static void Test_Forge_CastPaysAndNextShows()
    {
        var eng = Table(Forge, "", "", "h_plain h_red"); int id = Library0(eng); Pool(eng, (ManaColor.Colorless, 1)); TestHelpers.Cast(eng, 0, id);
        Assert.True(eng.State.Stack.Single().DefinitionId == "h_plain" && eng.State.Players[0].Mana.Total == 0, "cast and paid"); Assert.Equal("h_red", Seen(eng), "the next one"); CombatCards.Settle(eng); Assert.True(On(eng, "h_plain") is int o && O(eng, o).ControllerIndex == 0, "it resolves"); Finish(eng);
        var late = Table(Forge, "", "", "h_plain c_shot"); LeaveForced.Until(late, e => e.State.ActivePlayer == 1 && e.Pending is PriorityActionRequest { PlayerIndex: 0 }); Assert.Equal("", Offered(late, Library0(late)), "a creature spell on another player's turn"); Finish(late);
        var half = Table(Forge, "", "", "h_half"); id = Library0(half); Pool(half, (ManaColor.Colorless, 1)); TestHelpers.Cast(half, 0, id, null, PriorityActionType.CastAdventure); CombatCards.Settle(half);
        Assert.True(half.State.Players[0].Life == 23 && half.State.Exile.Any(x => O(half, x).DefinitionId == "h_half") && half.State.PlayPermissions?.Count == 1, "its Adventure, then exiled and castable from there (716.3d)"); Finish(half);
    }
    private static int On(GameEngine eng, string id, int p = 0) => LeaveForced.On(eng, p, id);

    /// <summary>401.5: only the Forge's controller, at any time, also without priority; not with no Forge or an empty library; two Forges are as one; a stolen one shows its new controller their own library. Ablation: everybody.</summary>
    [MtgTest]
    public static void Test_Forge_WhoSees()
    {
        var eng = Table(Forge + " " + Forge, "", "", "h_red"); Assert.Equal("h_red", Seen(eng), "two Forges"); Assert.Null(Seen(eng, 1), "not the other player"); Assert.Equal(1, eng.ViewFor(0).Self.LibraryTop is null ? 0 : 1, "one card");
        LeaveForced.Until(eng, e => e.Pending?.PlayerIndex == 1 && e.State.ActivePlayer == 1); Assert.Equal(O(eng, Library0(eng)).DefinitionId, Seen(eng), "without priority");
        foreach (int f in WardTests.All(eng, Forge, 0).Skip(1)) eng.TestMoveObject(f, Zone.Graveyard); CombatCards.Steal(eng, On(eng, Forge), 1);
        Assert.True(Seen(eng) == null && Seen(eng, 1) == O(eng, Library0(eng, 1)).DefinitionId, "its new controller sees their own top card"); eng.TestMoveObject(On(eng, Forge), Zone.Graveyard); Assert.True(Seen(eng) == null && Seen(eng, 1) == null, "nobody"); Finish(eng);
        var none = Table(Forge); foreach (int x in none.State.Players[0].Library.ToList()) none.TestMoveObject(x, Zone.Exile); Assert.Null(Seen(none), "no card"); Assert.True(none.Pending is PriorityActionRequest, "no crash");
        ActivatedAbilityTests.Must(Do(none, PriorityActionType.ActivateAbility, On(none, Forge)), "with an empty library"); CombatCards.Settle(none); FuzzTests.ValidateState(none);
        void Refusal() { var e = Table(Forge, "", "", "h_red"); int id = Library0(e); WardTests.PassTo(e, 1); var r = Do(e, PriorityActionType.CastSpell, id); Assert.True(!r.Ok && r.Rejection!.Reason.StartsWith("Illegal action", StringComparison.Ordinal), $"another player learns nothing: {r.Rejection?.Reason}"); }
        Refusal(); With(Top.EveryoneSees, Refusal, "everybody sees the top card");
    }

    /// <summary>{T}, pay 1 life: exiled face up; nobody may play it.</summary>
    [MtgTest]
    public static void Test_Forge_Exiles()
    {
        var eng = Table(Forge, "", "", "h_plain h_red"); int life = eng.State.Players[0].Life; ActivatedAbilityTests.Must(Do(eng, PriorityActionType.ActivateAbility, On(eng, Forge)), "the ability"); CombatCards.Settle(eng);
        var x = eng.ViewFor(1).Exile.Single(); Assert.True(x is { DefinitionId: "h_plain", FaceDown: false, ExiledWith: null, Playable: null } && eng.State.Players[0].Life == life - 1, "face up, 1 life"); Assert.Equal("", Offered(eng, x.ObjectId), "it can't be played"); Assert.Equal("h_red", Seen(eng), "the next one"); Finish(eng);
    }

    /// <summary>734.1: taken back at its target and at its payment: the same card on top, and nothing was logged about it.</summary>
    [MtgTest]
    public static void Test_Forge_TakenBack()
    {
        var eng = Table(Forge + " c_bear plains", "", "", "h_shot h_red"); int id = Library0(eng), n = eng.Log.Count;
        ActivatedAbilityTests.Must(Do(eng, PriorityActionType.CastSpell, id), "begin"); Assert.True(eng.Pending is TargetSelectionRequest && Seen(eng) == "h_shot", "the target; still shown"); Cancel(eng); Assert.True(Library0(eng) == id && Seen(eng) == "h_shot", "the same card");
        ActivatedAbilityTests.Must(Do(eng, PriorityActionType.CastSpell, id), "again"); var q = (TargetSelectionRequest)eng.Pending!; ActivatedAbilityTests.Must(eng.SubmitDecision(new TargetSelectionResponse(q.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, On(eng, "c_bear"))))), "target");
        Assert.True(eng.Pending is ManaSourcesRequest or ManaPaymentRequest && Seen(eng) == "h_shot", "the payment"); Cancel(eng); Assert.True(Library0(eng) == id && Seen(eng) == "h_shot" && !eng.Log.Skip(n).OfType<ObjectMovedZoneEvent>().Any(), "the same card, unmoved"); Finish(eng);
    }

    /// <summary>601.3: the permission is asked for as the cast begins: the Forge itself may be sacrificed for the mana. 401.5: while that sacrifice waits on a question (two effects want the card), no new top card shows. Ablation: it does.</summary>
    [MtgTest]
    public static void Test_Forge_SacrificedForTheCast_AndPaused()
    {
        var eng = Table("h_forge", "", "", "h_plain h_red"); int id = Library0(eng); ActivatedAbilityTests.Must(Do(eng, PriorityActionType.CastSpell, id), "begin");
        Pay(eng);
        Assert.True(eng.State.Stack.Length == 1, "cast, not waiting at " + eng.Pending); Assert.True(eng.State.Stack.Single().DefinitionId == "h_plain" && !eng.State.Battlefield.Any(b => O(eng, b).DefinitionId == "h_forge"), "cast, the Forge gone"); Assert.Null(Seen(eng), "nothing lets you look now"); CombatCards.Settle(eng); Finish(eng);
        void Paused()
        {
            var e = Table("h_forge " + Forge + " c_void c_void2", "", "", "h_plain h_red"); ActivatedAbilityTests.Must(Do(e, PriorityActionType.CastSpell, Library0(e)), "begin");
            Pay(e);
            Assert.True(e.Pending is ReplacementOrderRequest, "setup: the sacrifice waits on a choice, not " + e.Pending?.GetType().Name); Assert.Null(Seen(e), "no top card while it is being paid for");
            for (int i = 0; i < 6 && e.Pending is not PriorityActionRequest; i++) TestHelpers.AutoHandleNonPriority(e); Assert.Equal("h_red", Seen(e), "shown when it is done"); CombatCards.Settle(e); Finish(e);
        }
        Paused(); With(Top.ShownWhilePaying, Paused, "a new top card shows while paying");
    }

    /// <summary>I24 and the player surface: nothing another seat gets (view, requests, refusals, card facts, combat previews) differs when the card it may not see is another one; the cards are really there.</summary>
    [MtgTest]
    public static void Test_HiddenCards_NonInterference()
    {
        void Run()
        {
            var eng = Table(Forge + " h_five c_bear", Bridge, "c_bear", "h_shot h_plain c_any h_red h_x", 3); HideawayTests.Hide(eng, "h_red"); int down = eng.State.Exile.Single(), points = 0;
            Assert.True(eng.ViewFor(0).Exile.Single() is { DefinitionId: "h_red", FaceDown: true } && eng.ViewFor(1).Exile.Single() is { DefinitionId: "", FaceDown: true, ObjectId: var there } && there == down, "one sees it, the other sees that it is there");
            Assert.True(eng.Seat(0).CardFacts("h_red") != null && eng.Seat(1).CardFacts("h_red") == null && eng.Seat(2).CardFacts(O(eng, Library0(eng)).DefinitionId) == null, "facts");
            for (int step = 0; step < 40; step++)
            {
                foreach (int seat in new[] { 1, 2 })
                {
                    var s = eng.State; var other = eng.TestFork(s with { Objects = s.Objects.SetItem(down, O(eng, down) with { DefinitionId = "h_five" }).SetItem(Library0(eng), O(eng, Library0(eng)) with { DefinitionId = "h_half" }) }); points++;
                    Assert.Equal(PlayerSurfaceTests.Canon(eng.ViewFor(seat)), PlayerSurfaceTests.Canon(other.ViewFor(seat)), $"seat {seat}'s view"); Assert.True(!PlayerSurfaceTests.Canon(eng.ViewFor(seat)).Contains("h_red", StringComparison.Ordinal), "its name is nowhere");
                    if (eng.Pending?.PlayerIndex == seat && eng.Pending is PriorityActionRequest)
                        foreach (int id in new[] { down, Library0(eng) }) foreach (var t in new[] { PriorityActionType.CastSpell, PriorityActionType.PlayLand, PriorityActionType.ActivateAbility }) Assert.Equal(Do(eng.TestFork(), t, id).Rejection!.Reason, Do(other.TestFork(), t, id).Rejection!.Reason, "a refusal");
                    if (eng.Pending is PriorityActionRequest && eng.State.Stack.IsEmpty)
                    {
                        var attack = new CombatProposal(0, ImmutableArray.Create(new AttackAssignment(On(eng, "h_five"), 1)), default, default); string A(GameEngine e) => JsonSerializer.Serialize(e.PreviewCombatFor(seat, attack));
                        Assert.Equal(A(eng), A(other), "a preview");
                    }
                    var red = GameEngine.Redact(s, seat); Assert.True(red.Objects[down].DefinitionId == red.Objects[Library0(eng)].DefinitionId && red.Objects[down].DefinitionId != "h_red", "a preview's own copy holds neither");
                }
                Assert.Equal("h_red", eng.ViewFor(0).Exile.Single(c => c.ObjectId == down).DefinitionId, "the looker still may"); if (eng.Pending is PriorityActionRequest p) ActivatedAbilityTests.Must(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)), "pass"); else TestHelpers.AutoHandleNonPriority(eng);
            }
            Assert.True(points == 80, "points"); Finish(eng);
        }
        Run(); HideawayTests.With(Hideaway.Ablation.EveryoneSees, Run, "everybody sees the hidden card"); With(Top.EveryoneSees, Run, "everybody sees the top card");
    }

    [MtgTest]
    public static void Test_Forge_NearMisses_Refused()
        => HideawayTests.NearMisses("hidden-mystic-forge", new[] { ("creature spells", "{\"types\":[\"Artifact\"]},{\"colorless\":true}", "{\"types\":[\"Creature\"]},{\"colorless\":true}"), ("without the last ability", ",{\"kind\":\"activated\",\"costs\":[{\"cost\":\"tap\"},{\"cost\":\"payLife\",\"amount\":1}],\"effects\":[{\"node\":\"exileTop\",\"count\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}", "") },
            new[] { ("no look", "{\"kind\":\"static\",\"static\":\"seeTopCard\",\"players\":\"you\",\"duration\":\"whileSourceRemains\"},", ""), ("everyone looks", "\"seeTopCard\",\"players\":\"you\"", "\"seeTopCard\",\"players\":\"eachPlayer\""), ("everyone casts", "\"castFromTop\",\"players\":\"you\"", "\"castFromTop\",\"players\":\"eachPlayer\""),
                ("cards, not spells", "\"spells\":{\"of\":\"spell\"", "\"spells\":{\"of\":\"card\""), ("no spells", "\"spells\":{\"of\":\"spell\",\"anyOf\":[{\"types\":[\"Artifact\"]},{\"colorless\":true}]},", ""), ("for a while", "]},\"duration\":\"whileSourceRemains\"", "]},\"duration\":\"untilEndOfTurn\""),
                ("colorless cards elsewhere", "{\"node\":\"exileTop\",\"count\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}", "{\"node\":\"destroy\",\"target\":{\"of\":\"permanent\",\"mode\":\"target\",\"anyOf\":[{\"colorless\":true},{\"types\":[\"Creature\"]}]}}") });
}
