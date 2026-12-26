using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Text.Json;
// Instead draw/gainLife substitution (CR 614): the original event is
// skipped and the substituted events are emitted post-pass through the
// normal pausable paths, each re-entering replacement with the 614.5 chain
// exclusion (entries already applied up-chain get no second opportunity).
// The compounding test comes FIRST: two distinct draw→draw entries must
// fan one draw into exactly four (proves per-chain exclusion scoping across
// independent sub-chains — self-exclusion alone cannot distinguish this).

namespace MtgEngine.Tests;

public static class InsteadDrawGainTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.2\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Doc03(params string[] cards)
        => "{\"schemaVersion\":\"0.3\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Critter(string id, string name, string cost, int p, int t, string abilities)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + name
            + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"Creature\"],\"subtypes\":[\"Test\"],"
            + "\"power\":" + p + ",\"toughness\":" + t + ",\"abilities\":[" + abilities + "]}";

    private static string Repl(string ev, string scope, string node, string insteadParams, string duration)
        => "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"" + ev + "\",\"scope\":\"" + scope
            + "\"},\"instead\":{\"node\":\"" + node + "\"" + insteadParams
            + "},\"duration\":\"" + duration + "\"}";

    private static string Reflection(string id = "o_refl", string name = "Thought Test")
        => Critter(id, name, "{3}", 2, 2, Repl("draw", "you", "draw", ",\"amount\":2", "indefinite"));

    private static string Hush(string id = "o_hush")
        => Critter(id, "Hush Test", "{3}", 2, 2, Repl("draw", "you", "skip", "", "indefinite"));

    private static string Faith(string id, string name, int amount)
        => Critter(id, name, "{3}", 2, 2, Repl("lifeGain", "you", "gainLife", ",\"amount\":" + amount, "indefinite"));

    private static string Doubler(string id = "o_doub", string name = "Doubler Test")
        => Critter(id, name, "{3}", 2, 2, Repl("lifeGain", "you", "gainLife", ",\"mode\":\"double\"", "indefinite"));

    private static string Balm()
        => "{\"id\":\"t_balm\",\"oracleId\":\"t-balm\",\"name\":\"Balm Test\",\"manaCost\":\"{2}{W}\",\"types\":[\"Sorcery\"],"
            + "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"gainLife\",\"target\":\"you\",\"amount\":3}]}}";

    private static string Div2()
        => "{\"id\":\"t_div2\",\"oracleId\":\"t-div2\",\"name\":\"Div Test\",\"manaCost\":\"{2}{U}\",\"types\":[\"Sorcery\"],"
            + "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":2}]}}";

    private static string DrawBuddy()
        => Critter("t_buddy", "Buddy Test", "{3}", 2, 2,
            "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"draw\",\"scope\":\"you\"},"
            + "\"effects\":[{\"node\":\"gainLife\",\"target\":\"you\",\"amount\":1}]}");

    private static CardDatabase Overlay(params string[] cards)
    {
        var over = DslLoader.LoadFromJson(Doc(cards));
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in over.All) merged[d.Id] = d;
        return new CardDatabase(merged.Values);
    }

    private static readonly List<string> OppBase =
        TestHelpers.Deck(("swamp", 10), ("forest", 10), ("grizzly", 2), ("murder", 2));

    private static List<string> Mine(params (string id, int n)[] parts)
        => TestHelpers.Deck(parts);

    private static GameEngine Fresh2P(CardDatabase db, List<string> mine, List<string> opps, ulong seed)
    {
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2,
            Decklists = new List<List<string>> { mine, opps },
            Seed = seed,
            Cards = db,
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        return eng;
    }

    private static void EnsureMana(GameEngine eng, int player, ManaCost cost)
    {
        for (int i = 0; i < 12; i++)
        {
            TestHelpers.GoToMainFor(eng, player);
            TestHelpers.PlayLandThenTapAll(eng, player);
            if (eng.State.Players[player].Mana.CanPay(cost)) return;
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        }
        throw new Exception($"could not assemble {cost} for player {player}");
    }

    private static void WithManualOrder(Action body)
    {
        TestHelpers.AutoAnswerReplacementOrder = false;
        try { body(); }
        finally { TestHelpers.AutoAnswerReplacementOrder = true; }
    }

    private static void AssertReplayEqual(GameEngine eng)
    {
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        Assert.True(GameSerialization.StatesEqual(eng.State, rebuilt), "replay-from-log must equal live state");
    }

    private static string OutcomeOf(string report, string card)
    {
        using var doc = JsonDocument.Parse(report);
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            if (r.GetProperty("card").GetString() == card)
                return r.GetProperty("outcome").GetString() + "|" + r.GetProperty("reason").GetString();
        return "missing";
    }

    /// <summary>Drive turns (no combat) until a ReplacementOrderRequest is
    /// pending (auto-answer disabled). Handles priority/declarations/triggers.</summary>
    private static ReplacementOrderRequest DriveToDrawReplacement(GameEngine eng)
    {
        for (int i = 0; i < 2000; i++)
        {
            TestHelpers.AutoHandleNonPriority(eng); // replacement left pending (flag off)
            var p = eng.Pending;
            if (p is ReplacementOrderRequest ror) return ror;
            if (p is DeclareAttackersRequest dar)
            {
                var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, dar.PlayerIndex, ImmutableArray<AttackAssignment>.Empty));
                if (!r.Ok) throw new Exception("attackers: " + r.Rejection?.Reason);
            }
            else if (p is DeclareBlockersRequest dbr)
            {
                var r = eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex, ImmutableArray<BlockAssignment>.Empty));
                if (!r.Ok) throw new Exception("blockers: " + r.Rejection?.Reason);
            }
            else if (p is PriorityActionRequest pr)
            {
                var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                if (!r.Ok) throw new Exception("pass: " + r.Rejection?.Reason);
            }
            else if (p == null) throw new Exception("idle without a replacement request");
            else throw new Exception($"stuck on {p.GetType().Name}");
        }
        throw new Exception("never reached a replacement request");
    }

    private static int EntryId(GameEngine eng, int sourceObjectId)
        => eng.Log.OfType<ReplacementCreatedEvent>().First(e => e.Effect.SourceObjectId == sourceObjectId).Effect.Id;

    /// <summary>Advance exactly one player-0 draw step and count its draws.</summary>
    private static int WindowOneDrawStep(GameEngine eng, out int mark)
    {
        TestHelpers.GoToMainFor(eng, 1);
        mark = eng.Log.Count;
        int before = eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0);
        int t = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t && e.State.Step == TurnStep.Main1
            && e.Pending is PriorityActionRequest, 1200);
        return eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0) - before;
    }

    [MtgTest]
    public static void Test_Instead_TwoReflectionsCompoundToFour()
    {
        // THE structural test: two distinct draw→draw2 entries, one original
        // draw. Each sub-chain excludes only its own up-chain applications,
        // so R2 fires in BOTH sub-chains: exactly four draws, R1 ×1, R2 ×2.
        // A shared/global used-set would yield 3 (R2 blocked on the sibling).
        var db = Overlay(Reflection("o_refl1", "Reflection One"), Reflection("o_refl2", "Reflection Two"));
        var eng = Fresh2P(db, Mine(("forest", 20), ("o_refl1", 4), ("o_refl2", 4)), new List<string>(OppBase), 701);
        int r1 = TestHelpers.SetupCreature(eng, 0, "o_refl1");
        int r2 = TestHelpers.SetupCreature(eng, 0, "o_refl2");
        int id1 = EntryId(eng, r1), id2 = EntryId(eng, r2);
        int handBefore = eng.State.Players[0].Hand.Length;
        int got = WindowOneDrawStep(eng, out int mark);
        Assert.Equal(4, got);
        Assert.Equal(handBefore + 4, eng.State.Players[0].Hand.Length);
        var apps = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Where(a => a.Kind == "draw").ToList();
        Assert.Equal(1, apps.Count(a => a.ReplacementId == id1));
        Assert.Equal(2, apps.Count(a => a.ReplacementId == id2));
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Instead_SelfChainTerminates()
    {
        var db = Overlay(Reflection());
        var eng = Fresh2P(db, Mine(("forest", 20), ("o_refl", 4)), new List<string>(OppBase), 702);
        int r = TestHelpers.SetupCreature(eng, 0, "o_refl");
        int id = EntryId(eng, r);
        int got = WindowOneDrawStep(eng, out int mark);
        Assert.Equal(2, got);
        var apps = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Where(a => a.Kind == "draw").ToList();
        Assert.Equal(1, apps.Count);
        Assert.Equal(id, apps[0].ReplacementId);
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Instead_SpellDrawFansOut()
    {
        var db = Overlay(Reflection(), Div2());
        var eng = Fresh2P(db, Mine(("island", 12), ("o_refl", 4), ("t_div2", 4)), new List<string>(OppBase), 703);
        int r = TestHelpers.SetupCreature(eng, 0, "o_refl");
        int id = EntryId(eng, r);
        TestHelpers.DrawUntilHas(eng, 0, "t_div2", 1);
        TestHelpers.GoToMainFor(eng, 0);
        EnsureMana(eng, 0, new ManaCost(0, 1, 0, 0, 0, 0, 2));
        int handBefore = eng.State.Players[0].Hand.Length;
        int mark = eng.Log.Count;
        int div = TestHelpers.HandCardOf(eng, 0, "t_div2");
        TestHelpers.Cast(eng, 0, div);
        TestHelpers.ResolveAll(eng);
        // Spell draws 2; each is substituted to 2 (chain exclusion per draw).
        Assert.Equal(handBefore - 1 + 4, eng.State.Players[0].Hand.Length);
        Assert.Equal(2, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.Kind == "draw" && a.ReplacementId == id));
        Assert.True(eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Draw),
            "spell still resolves (tail runs after the emission)");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Instead_FaithmenderSingleFlat()
    {
        var db = Overlay(Faith("o_faith", "Faith Test", 2), Balm());
        var eng = Fresh2P(db, Mine(("plains", 12), ("o_faith", 4), ("t_balm", 4)), new List<string>(OppBase), 704);
        int f = TestHelpers.SetupCreature(eng, 0, "o_faith");
        int id = EntryId(eng, f);
        TestHelpers.DrawUntilHas(eng, 0, "t_balm", 1);
        TestHelpers.GoToMainFor(eng, 0);
        EnsureMana(eng, 0, new ManaCost(1, 0, 0, 0, 0, 0, 2));
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "t_balm"));
        TestHelpers.ResolveAll(eng);
        Assert.Equal(22, eng.State.Players[0].Life); // gain 3 -> gain 2 instead (flat schema shape, not doubling)
        var apps = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Where(a => a.Kind == "gainLife").ToList();
        Assert.Equal(1, apps.Count);
        Assert.Equal(id, apps[0].ReplacementId);
        Assert.False(eng.Log.Skip(mark).OfType<TriggerPlacedEvent>().Any(), "gains place no triggers (no gain trigger event)");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Instead_FaithmenderDoubleReenters()
    {
        var db = Overlay(Faith("o_faith1", "Faith One", 5), Faith("o_faith2", "Faith Two", 5), Balm());
        var eng = Fresh2P(db, Mine(("plains", 12), ("o_faith1", 4), ("o_faith2", 4), ("t_balm", 4)), new List<string>(OppBase), 705);
        int f1 = TestHelpers.SetupCreature(eng, 0, "o_faith1");
        int f2 = TestHelpers.SetupCreature(eng, 0, "o_faith2");
        int id1 = EntryId(eng, f1), id2 = EntryId(eng, f2);
        TestHelpers.DrawUntilHas(eng, 0, "t_balm", 1);
        TestHelpers.GoToMainFor(eng, 0);
        EnsureMana(eng, 0, new ManaCost(1, 0, 0, 0, 0, 0, 2));
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "t_balm"));
        TestHelpers.ResolveAll(eng);
        // Gain 3 -> 5 (first) -> 5 (second re-enters; first is excluded).
        Assert.Equal(25, eng.State.Players[0].Life);
        Assert.Equal(1, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.Kind == "gainLife" && a.ReplacementId == id1));
        Assert.Equal(1, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.Kind == "gainLife" && a.ReplacementId == id2));
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Instead_ReflectionVsHushBothOrders()
    {
        var db = Overlay(Reflection(), Hush());
        var eng = Fresh2P(db, Mine(("forest", 20), ("o_refl", 4), ("o_hush", 4)), new List<string>(OppBase), 706);
        int r = TestHelpers.SetupCreature(eng, 0, "o_refl");
        int h = TestHelpers.SetupCreature(eng, 0, "o_hush");
        int idR = EntryId(eng, r), idH = EntryId(eng, h);
        // Reflection-first: 2 substituted draws, Hush (not excluded) skips each.
        int drawsBefore = eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0);
        int handBefore = eng.State.Players[0].Hand.Length;
        int logBefore = eng.Log.Count;
        WithManualOrder(() =>
        {
            var req = DriveToDrawReplacement(eng);
            Assert.Equal(2, req.CandidateReplacementIds.Length);
            var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                ImmutableArray.Create(idR, idH)));
            Assert.True(ok.Ok, ok.Rejection?.Reason);
            Assert.True(eng.Pending is PriorityActionRequest, "no further request: substituted draws hit Hush alone (fast path)");
        });
        Assert.Equal(0, eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0) - drawsBefore);
        Assert.Equal(handBefore, eng.State.Players[0].Hand.Length);
        Assert.Equal(1, eng.Log.Skip(logBefore).OfType<ReplacementAppliedEvent>().Count(a => a.ReplacementId == idR));
        Assert.Equal(2, eng.Log.Skip(logBefore).OfType<ReplacementAppliedEvent>().Count(a => a.ReplacementId == idH));
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
        // Hush-first on the next draw step: original skipped, Reflection never applies.
        int drawsMid = eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0);
        int logMid = eng.Log.Count;
        int handMid = eng.State.Players[0].Hand.Length;
        WithManualOrder(() =>
        {
            var req = DriveToDrawReplacement(eng);
            Assert.Equal(2, req.CandidateReplacementIds.Length);
            var ok = eng.SubmitDecision(new ReplacementOrderResponse(req.RequestId, 0,
                ImmutableArray.Create(idH, idR)));
            Assert.True(ok.Ok, ok.Rejection?.Reason);
            Assert.True(eng.Pending is PriorityActionRequest, "skip ends it: nothing to substitute");
        });
        Assert.Equal(0, eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0) - drawsMid);
        Assert.Equal(handMid, eng.State.Players[0].Hand.Length);
        Assert.Equal(0, eng.Log.Skip(logMid).OfType<ReplacementAppliedEvent>().Count(a => a.ReplacementId == idR));
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Instead_DrawTriggersPerCard_GainTriggersNone()
    {
        var db = Overlay(Reflection(), DrawBuddy(), Faith("o_faith", "Faith Test", 2), Balm());
        var eng = Fresh2P(db, Mine(("forest", 12), ("plains", 8), ("o_refl", 4), ("t_buddy", 4), ("o_faith", 2), ("t_balm", 2)),
            new List<string>(OppBase), 707);
        int buddy = TestHelpers.SetupCreature(eng, 0, "t_buddy");
        int refl = TestHelpers.SetupCreature(eng, 0, "o_refl");
        int mark = eng.Log.Count;
        int lifeBefore = eng.State.Players[0].Life;
        TestHelpers.GoToMainFor(eng, 1);
        int t = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t && e.State.Step == TurnStep.Main1
            && e.Pending is PriorityActionRequest, 1200);
        // One turn draw -> 2 substituted draws -> buddy triggers twice (gain 1 each).
        Assert.Equal(2, eng.Log.Skip(mark).OfType<TriggerPlacedEvent>().Count(e => e.DefinitionId == "t_buddy"));
        // Faithmender idle (no gains) must not matter here; buddy gains are plain.
        Assert.Equal(lifeBefore + 2, eng.State.Players[0].Life);
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Instead_LoaderPairings()
    {
        var okDraw = DslLoader.LoadFromJson(Doc(Critter("x_rd", "X", "{3}", 2, 2,
            Repl("draw", "you", "draw", ",\"amount\":2", "indefinite")))).Get("x_rd");
        Assert.True(okDraw.Supported, okDraw.UnsupportedReason ?? "");
        var okGain = DslLoader.LoadFromJson(Doc(Critter("x_rg", "X", "{3}", 2, 2,
            Repl("lifeGain", "you", "gainLife", ",\"amount\":2", "indefinite")))).Get("x_rg");
        Assert.True(okGain.Supported, okGain.UnsupportedReason ?? "");
        var cases = new (string id, string ev, string node, string prm, string needle)[]
        {
            ("x_d0", "draw", "draw", ",\"amount\":0", "amount"),
            ("x_dm", "draw", "draw", "", "amount"),
            ("x_g0", "lifeGain", "gainLife", ",\"amount\":0", "amount"),
            ("x_x1", "draw", "gainLife", ",\"amount\":2", "draw"),
            ("x_x2", "lifeGain", "draw", ",\"amount\":2", "lifeGain"),
            ("x_x3", "lifeLoss", "gainLife", ",\"amount\":2", "lifeGain"),
            ("x_xt", "draw", "draw", ",\"amount\":2,\"target\":\"you\"", "target"),
            ("x_xd", "draw", "draw", ",\"amount\":2,\"destination\":\"exile\"", "destination"),
        };
        foreach (var (id, ev, node, prm, needle) in cases)
        {
            var d = DslLoader.LoadFromJson(Doc(Critter(id, "X", "{3}", 2, 2,
                Repl(ev, "you", node, prm, "indefinite")))).Get(id);
            Assert.False(d.Supported, id + " must be unsupported");
            Assert.Contains(d.UnsupportedReason ?? "", needle);
        }
    }

    [MtgTest]
    public static void Test_Instead_ManifestFlip()
    {
        using var doc = JsonDocument.Parse(DslCapabilities.ToJson());
        var root = doc.RootElement;
        Assert.Equal("0.3.80", root.GetProperty("engine").GetString());
        var nodes = root.GetProperty("insteadNodes").EnumerateArray().Select(e => e.GetString()).ToHashSet();
        Assert.True(nodes.SetEquals(new[] { "skip", "moveZone", "preventDamage", "draw", "gainLife", "createToken", "enterTapped", "enterUntapped", "enterWithCounters", "enterAsCopy", "choose", "addDamage", "lifeFloor", "riot" }),
            "instead nodes must be exactly the hook six + C1's three entry modifications + batch 3's enterAsCopy and choose (v0.27) + batch 4's addDamage and lifeFloor (v0.28, D76) + riot (v0.46, D106)");
        Assert.Equal(0, root.GetProperty("insteadNodesDefinedNotImplemented").GetArrayLength());
    }

    // --- doubling op-mode (0.2.14): mode=double on gainLife only ---

    [MtgTest]
    public static void Test_Instead_DoublingBinds()
    {
        var db = Overlay(Doubler());
        var d = db.Get("o_doub");
        Assert.True(d.Supported, d.UnsupportedReason ?? "");
        Assert.True(d.Replacements != null && d.Replacements.Count == 1, "one replacement ability");
        var r = d.Replacements![0];
        Assert.True(r.InsteadDoubles, "mode=double sets InsteadDoubles");
        Assert.Equal(0, r.InsteadAmount);
        // The 0.3-marked file loads identically (lenient: 0.2-marked mode cards load too).
        var db03 = DslLoader.LoadFromJson(Doc03(Doubler()));
        Assert.True(db03.Get("o_doub").Supported, db03.Get("o_doub").UnsupportedReason ?? "");
        Assert.True(db03.Get("o_doub").Replacements![0].InsteadDoubles);
        var cases = new (string id, string ev, string node, string prm, string needle)[]
        {
            ("x_both", "lifeGain", "gainLife", ",\"mode\":\"double\",\"amount\":2", "amount"),
            ("x_bogus", "lifeGain", "gainLife", ",\"mode\":\"triple\"", "mode"),
            ("x_draw", "draw", "draw", ",\"mode\":\"double\"", "mode"),
            ("x_skip", "draw", "skip", ",\"mode\":\"double\"", "mode"),
            ("x_move", "dies", "moveZone", ",\"destination\":\"exile\",\"mode\":\"double\"", "mode"),
            ("x_prev", "damage", "preventDamage", ",\"amount\":2,\"target\":\"you\",\"mode\":\"double\"", "mode"),
            ("x_loss", "lifeLoss", "gainLife", ",\"mode\":\"double\"", "lifeGain"),
        };
        foreach (var (id, ev, node, prm, needle) in cases)
        {
            var dd = DslLoader.LoadFromJson(Doc(Critter(id, "X", "{3}", 2, 2,
                Repl(ev, "you", node, prm, "indefinite")))).Get(id);
            Assert.False(dd.Supported, id + " must be unsupported");
            Assert.Contains(dd.UnsupportedReason ?? "", needle);
        }
    }

    [MtgTest]
    public static void Test_Instead_DoublingSingle()
    {
        var db = Overlay(Doubler(), Balm());
        var eng = Fresh2P(db, Mine(("plains", 12), ("o_doub", 4), ("t_balm", 4)), new List<string>(OppBase), 708);
        int d = TestHelpers.SetupCreature(eng, 0, "o_doub");
        int id = EntryId(eng, d);
        TestHelpers.DrawUntilHas(eng, 0, "t_balm", 1);
        TestHelpers.GoToMainFor(eng, 0);
        EnsureMana(eng, 0, new ManaCost(1, 0, 0, 0, 0, 0, 2));
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "t_balm"));
        TestHelpers.ResolveAll(eng);
        Assert.Equal(26, eng.State.Players[0].Life); // gain 3 -> doubled to 6
        var apps = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Where(a => a.Kind == "gainLife").ToList();
        Assert.Equal(1, apps.Count);
        Assert.Equal(id, apps[0].ReplacementId);
        Assert.Contains(apps[0].Note, "doubled");
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Instead_DoublingTwoDoublers()
    {
        var db = Overlay(Doubler("o_doub1", "Doubler One"), Doubler("o_doub2", "Doubler Two"), Balm());
        var eng = Fresh2P(db, Mine(("plains", 12), ("o_doub1", 4), ("o_doub2", 4), ("t_balm", 4)), new List<string>(OppBase), 709);
        int d1 = TestHelpers.SetupCreature(eng, 0, "o_doub1");
        int d2 = TestHelpers.SetupCreature(eng, 0, "o_doub2");
        int id1 = EntryId(eng, d1), id2 = EntryId(eng, d2);
        TestHelpers.DrawUntilHas(eng, 0, "t_balm", 1);
        TestHelpers.GoToMainFor(eng, 0);
        EnsureMana(eng, 0, new ManaCost(1, 0, 0, 0, 0, 0, 2));
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "t_balm"));
        TestHelpers.ResolveAll(eng);
        // Gain 3 -> 6 (first) -> 12 (second re-enters; first is excluded).
        Assert.Equal(32, eng.State.Players[0].Life);
        Assert.Equal(1, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.Kind == "gainLife" && a.ReplacementId == id1));
        Assert.Equal(1, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.Kind == "gainLife" && a.ReplacementId == id2));
        FuzzTests.ValidateState(eng);
        AssertReplayEqual(eng);
    }

    [MtgTest]
    public static void Test_Instead_DoublingVsFlatOrders()
    {
        // Doubler-first (timestamp order): 3 -> 6, then flat 5 wins.
        {
            var db = Overlay(Doubler(), Faith("o_flat", "Flat Test", 5), Balm());
            var eng = Fresh2P(db, Mine(("plains", 12), ("o_doub", 4), ("o_flat", 4), ("t_balm", 4)), new List<string>(OppBase), 710);
            int d = TestHelpers.SetupCreature(eng, 0, "o_doub");
            int f = TestHelpers.SetupCreature(eng, 0, "o_flat");
            int idD = EntryId(eng, d), idF = EntryId(eng, f);
            TestHelpers.DrawUntilHas(eng, 0, "t_balm", 1);
            TestHelpers.GoToMainFor(eng, 0);
            EnsureMana(eng, 0, new ManaCost(1, 0, 0, 0, 0, 0, 2));
            int mark = eng.Log.Count;
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "t_balm"));
            TestHelpers.ResolveAll(eng);
            Assert.Equal(25, eng.State.Players[0].Life);
            Assert.Equal(1, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.Kind == "gainLife" && a.ReplacementId == idD));
            Assert.Equal(1, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.Kind == "gainLife" && a.ReplacementId == idF));
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        }
        // Flat-first (timestamp order): 3 -> 5, then the doubler sees 10.
        {
            var db = Overlay(Faith("o_flat", "Flat Test", 5), Doubler(), Balm());
            var eng = Fresh2P(db, Mine(("plains", 12), ("o_flat", 4), ("o_doub", 4), ("t_balm", 4)), new List<string>(OppBase), 711);
            int f = TestHelpers.SetupCreature(eng, 0, "o_flat");
            int d = TestHelpers.SetupCreature(eng, 0, "o_doub");
            int idF = EntryId(eng, f), idD = EntryId(eng, d);
            TestHelpers.DrawUntilHas(eng, 0, "t_balm", 1);
            TestHelpers.GoToMainFor(eng, 0);
            EnsureMana(eng, 0, new ManaCost(1, 0, 0, 0, 0, 0, 2));
            int mark = eng.Log.Count;
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "t_balm"));
            TestHelpers.ResolveAll(eng);
            Assert.Equal(30, eng.State.Players[0].Life);
            Assert.Equal(1, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.Kind == "gainLife" && a.ReplacementId == idF));
            Assert.Equal(1, eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Count(a => a.Kind == "gainLife" && a.ReplacementId == idD));
            FuzzTests.ValidateState(eng);
            AssertReplayEqual(eng);
        }
    }

    [MtgTest]
    public static void Test_Instead_DoublingDescribeGolden()
    {
        var db = Overlay(Doubler());
        Assert.Contains(Describe.Card(db.Get("o_doub")), "gain twice that much life instead");
    }

    [MtgTest]
    public static void Test_Instead_DoublingCheckCardPass()
    {
        string doubOut = OutcomeOf(CheckCard.RunJson(Doc(Doubler())), "o_doub");
        Assert.True(doubOut.StartsWith("pass"), doubOut);
    }
}
