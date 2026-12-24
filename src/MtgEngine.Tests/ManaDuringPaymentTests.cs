using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.34: a seeded answer to a ManaSourcesRequest for the random drivers (I8: the answer is logged like any other).
/// With a generator: a shuffled greedy pick (one option per object) until the pool pays, a few tries; otherwise, or with no
/// generator, the engine's own suggestion.</summary>
internal static class ManaSourcesBot
{
    internal static ManaSourcesResponse Respond(ManaSourcesRequest q, Random? rng)
    {
        if (MostTaps && q.Convoke != null) return new ManaSourcesResponse(q.RequestId, q.PlayerIndex, ImmutableArray<int>.Empty) { Convoke = Taps(q, Enumerable.Range(0, q.Convoke.Value.Length), 1000, new HashSet<int>()).Picks };
        if (rng != null)
            for (int attempt = 0; attempt < 8; attempt++)
            {
                var used = new HashSet<int>();
                var pick = new List<int>();
                var (taps, cost) = q.Convoke is { } cv ? Taps(q, Enumerable.Range(0, cv.Length).OrderBy(_ => rng.Next()).ToList(), rng.Next(5), used) : (default, q.Cost); // D97: up to four permanents tapped, the rest in mana
                var pool = q.Pool;
                foreach (var i in Enumerable.Range(0, q.Options.Length).OrderBy(_ => rng.Next()).ToList())
                {
                    if (pool.CanPay(cost)) break;
                    if (!used.Add(q.Options[i].ObjectId)) continue;
                    pick.Add(i);
                    var p = q.Options[i].Produced;
                    pool = new ManaPool(pool.White + p.White, pool.Blue + p.Blue, pool.Black + p.Black, pool.Red + p.Red, pool.Green + p.Green, pool.Colorless + p.Colorless);
                }
                if (pool.CanPay(cost)) return new ManaSourcesResponse(q.RequestId, q.PlayerIndex, pick.ToImmutableArray()) { Convoke = taps.IsDefaultOrEmpty ? null : taps };
            }
        return new ManaSourcesResponse(q.RequestId, q.PlayerIndex, q.Suggested) { Convoke = q.SuggestedConvoke };
    }
    /// <summary>Set by check-card (D97): tap as many permanents as the cost has room for.</summary>
    [ThreadStatic] internal static bool MostTaps;
    private static (ImmutableArray<int> Picks, ManaCost Left) Taps(ManaSourcesRequest q, IEnumerable<int> order, int most, HashSet<int> used)
    {
        var picks = ImmutableArray<int>.Empty; var left = q.Cost;
        foreach (int i in order)
        {
            if (picks.Length >= most) break;
            if (used.Contains(q.Convoke!.Value[i].ObjectId) || GameEngine.LeftAfter(q.Cost, picks.Add(i).Sort().Select(k => q.Convoke.Value[k])) is not { Count: > 0 } ways) continue;
            picks = picks.Add(i); left = ways[0]; used.Add(q.Convoke.Value[i].ObjectId);
        }
        return (picks, left);
    }
}

/// <summary>0.3.34 (ruling 84d2701, walkthrough 2026-12-10-mana-during-payment.md, D68): targets an activation's untapped mana could
/// pay for are offered (601.2c), and a short pool is topped up by tapping sources while paying (601.2g, 605.3a). The playtest bug:
/// Basilisk Collar could not equip Dáin while Dwarven Mauler (equip to it costs {2} less) was out. Every scenario ends with
/// ValidateState and replay-from-log equality (CostModifierTests.Finish).</summary>
public static class ManaDuringPaymentTests
{
    private const string TapperId = "t_mp_tapper", FilterId = "t_mp_filter", ArborId = "t_mp_arbor";
    private static CardDatabase? _db;
    private static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = DeckGameTests.ScenarioDb().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in BCards.Load()) merged[d.Id] = d;
        // {T}: add {C}; and {1}, {T}: 1 damage to target creature: its own source must never pay for it (601.2h needs it untapped).
        var tapper = "{\"id\":\"" + TapperId + "\",\"oracleId\":\"" + TapperId + "\",\"name\":\"Test Tapper\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"abilities\":["
            + BCards.Act(BCards.Tap, BCards.AddMana("C")) + ","
            + BCards.Act(BCards.Mana("{1}") + "," + BCards.Tap, BCards.Dmg(1, "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}")) + "]}";
        var filter = "{\"id\":\"" + FilterId + "\",\"oracleId\":\"" + FilterId + "\",\"name\":\"Test Filter\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"abilities\":["
            + BCards.Act(BCards.Mana("{1}") + "," + BCards.Tap, BCards.AddMana("C", ",\"amount\":2")) + "]}";
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.7\",\"cards\":[" + tapper + "," + filter + "]}").All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        // 0.3.36 (F4): a land creature with a {T} mana ability (Dryad Arbor's shape; 302.6 applies to it like any creature).
        var arbor = "{\"id\":\"" + ArborId + "\",\"oracleId\":\"" + ArborId + "\",\"name\":\"Test Arbor\",\"manaCost\":\"\",\"types\":[\"Land\",\"Creature\"],"
            + "\"power\":1,\"toughness\":1,\"abilities\":[" + BCards.Act(BCards.Tap, BCards.AddMana("G")) + "]}";
        foreach (var d in DslLoader.LoadFromJson("{\"schemaVersion\":\"0.25\",\"cards\":[" + arbor + "]}").All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }

    /// <summary>Player 0's permanents fetched onto the battlefield (plateaus for land), then player 0's next precombat main phase:
    /// every land untapped, the pool empty.</summary>
    internal static GameEngine Board(ulong seed, string[] perms, (int, string)[]? later = null, params string[] p0Spells)
    {
        var eng = CostModifierTests.SetupWith(Db(), "plateau", 2, seed, new[] { (0, perms) }, later ?? Array.Empty<(int, string)>(), p0Spells);
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1);
        Assert.Equal(0, eng.State.Players[0].Mana.Total, "setup: the pool is empty");
        return eng;
    }
    internal static int Mine(GameEngine eng, string id)
        => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == 0);
    private static void Ok(SubmitResult r) => LeaveForced.Ok(r);
    internal static PriorityActionRequest Prio(GameEngine eng) => (PriorityActionRequest)eng.Pending!;
    internal static AbilityTargetsRequest StartEquip(GameEngine eng, int equipment)
    {
        var pr = Prio(eng);
        var a = pr.Available.Single(x => x.Type == PriorityActionType.ActivateAbility && x.CardObjectId == equipment);
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, a.Type, equipment, a.AbilityIndex)));
        return (AbilityTargetsRequest)eng.Pending!;
    }
    internal static void Target(GameEngine eng, AbilityTargetsRequest tr, int id)
        => Ok(eng.SubmitDecision(new AbilityTargetsResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, id)))));
    internal static void PayRest(GameEngine eng)
    {
        if (eng.Pending is AbilityManaPaymentRequest mp) Ok(eng.SubmitDecision(new AbilityManaPaymentResponse(mp.RequestId, 0, 0)));
        if (eng.Pending is ManaPaymentRequest cp) Ok(eng.SubmitDecision(new ManaPaymentResponse(cp.RequestId, 0, null)));
    }
    private static int TappedLands(GameEngine eng)
        => eng.State.Battlefield.Count(x => eng.State.Objects[x].DefinitionId == "plateau" && eng.State.Objects[x].ControllerIndex == 0 && eng.State.Objects[x].Tapped);

    // ---------------------------------------------------------------- 1. the playtest bug (and its ablation)
    private static void CollarOntoDain()
    {
        var eng = Board(8401, new[] { "dain_of_the_ancient_halls", "dwarven_mauler", "basilisk_collar" });
        int dain = Mine(eng, "dain_of_the_ancient_halls"), mauler = Mine(eng, "dwarven_mauler"), collar = Mine(eng, "basilisk_collar");
        var eq = Prio(eng).Available.Single(x => x.Type == PriorityActionType.ActivateAbility && x.CardObjectId == collar);
        Assert.True(eq.Payable && eq.ManaPlan.IsEmpty, "the playtest's situation: Equip is payable now (free onto Mauler), so no mana plan");
        var tr = StartEquip(eng, collar);
        Assert.True(tr.Options.Any(o => o.Id == mauler), "Mauler is offered");
        Assert.True(tr.Options.Any(o => o.Id == dain), "Dáin is offered: the untapped lands pay Equip {2} (601.2c)");
        int mark = eng.Log.Count;
        Target(eng, tr, dain);
        var ms = (ManaSourcesRequest)eng.Pending!;
        Assert.Equal(ManaCost.Parse("{2}"), ms.Cost, "the locked total (601.2f)");
        Assert.Equal(2, ms.Suggested.Length, "the plan taps two lands");
        Assert.True(ms.Options.All(o => EffectHooks.DerivedController(eng.State.Objects[o.ObjectId], eng.State, eng.Cards) == 0),
            "only the payer's own permanents are offered (no hidden information)");
        var used = ms.Suggested.Select(i => ms.Options[i].ObjectId).ToHashSet();
        Ok(eng.SubmitDecision(ManaSourcesBot.Respond(ms, null)));
        PayRest(eng);
        Assert.True(used.All(id => eng.State.Objects[id].Tapped), "the chosen lands are tapped");
        Assert.Equal(0, eng.State.Players[0].Mana.Total, "the {2} was paid");
        var tail = eng.Log.Skip(mark).ToList();
        int iAct = tail.FindIndex(e => e is AbilityActivatedEvent), iTap = tail.FindIndex(e => e is ObjectTappedEvent t && used.Contains(t.ObjectId));
        int iAdd = tail.FindIndex(e => e is ManaAddedEvent), iPay = tail.FindIndex(e => e is ManaPoolSetEvent);
        Assert.True(iAct >= 0 && iAct < iTap && iTap < iAdd && iAdd < iPay, $"announce, then mana abilities, then payment (602.2a, 601.2g-h): {iAct} {iTap} {iAdd} {iPay}");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(dain, EffectHooks.HostOf(eng.State.Objects[collar], eng.State)?.Id, "Basilisk Collar is on Dáin");
        CostModifierTests.Finish(eng);
    }

    [MtgTest] public static void Test_MP_CollarOntoDain_WithMaulerOut_TapsWhilePaying() => CollarOntoDain();

    [MtgTest]
    public static void Test_MP_Ablation_PoolOnlyTargets_Fails()
    {
        GameEngine.TestMpAblation = GameEngine.MpAblation.PoolOnlyTargets;
        string? line = null;
        try { CollarOntoDain(); } catch (Exception ex) { line = ex.Message.Split('\n')[0]; }
        finally { GameEngine.TestMpAblation = GameEngine.MpAblation.None; }
        Assert.True(line != null, "ablation PoolOnlyTargets: the playtest test passed");
        Console.WriteLine("  MP-ABLATION PoolOnlyTargets: " + line);
    }

    // ---------------------------------------------------------------- 2-3. nothing new is asked when the pool already pays
    [MtgTest]
    public static void Test_MP_MaulerTarget_FreeEquip_NoSourcesAsked()
    {
        var eng = Board(8402, new[] { "dain_of_the_ancient_halls", "dwarven_mauler", "basilisk_collar" });
        int mauler = Mine(eng, "dwarven_mauler"), collar = Mine(eng, "basilisk_collar");
        int tapped = TappedLands(eng);
        Target(eng, StartEquip(eng, collar), mauler);
        Assert.False(eng.Pending is ManaSourcesRequest, "a {0} total asks for no sources");
        TestHelpers.ResolveAll(eng);
        Assert.Equal(mauler, EffectHooks.HostOf(eng.State.Objects[collar], eng.State)?.Id, "the Collar is on Mauler");
        Assert.Equal(tapped, TappedLands(eng), "no land was tapped");
        CostModifierTests.Finish(eng);
    }

    [MtgTest]
    public static void Test_MP_PoolAlreadyPays_NoSourcesAsked()
    {
        var eng = Board(8403, new[] { "dain_of_the_ancient_halls", "dwarven_mauler", "basilisk_collar" });
        int dain = Mine(eng, "dain_of_the_ancient_halls"), collar = Mine(eng, "basilisk_collar");
        foreach (var land in eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == "plateau" && eng.State.Objects[x].ControllerIndex == 0).Take(2).ToArray())
            TestHelpers.TapForMana(eng, 0, land);
        Target(eng, StartEquip(eng, collar), dain);
        Assert.False(eng.Pending is ManaSourcesRequest, "the floating {2} pays: no sources asked");
        PayRest(eng);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(dain, EffectHooks.HostOf(eng.State.Objects[collar], eng.State)?.Id, "the Collar is on Dáin");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- 4. rejections, and the ability's own {T} source
    [MtgTest]
    public static void Test_MP_Rejections_LeaveEverythingUnchanged()
    {
        var eng = Board(8404, new[] { "dain_of_the_ancient_halls", "basilisk_collar", TapperId, "grizzly" });
        int dain = Mine(eng, "dain_of_the_ancient_halls"), collar = Mine(eng, "basilisk_collar"), tapper = Mine(eng, TapperId);
        Target(eng, StartEquip(eng, collar), dain);
        var ms = (ManaSourcesRequest)eng.Pending!;
        Assert.True(ms.Options.Any(o => o.ObjectId == tapper), "for the Collar, the tapper's {T}: add {C} is a source");
        int logN = eng.Log.Count;
        void Rejected(ImmutableArray<int> chosen, string why)
        {
            var r = eng.SubmitDecision(new ManaSourcesResponse(ms.RequestId, 0, chosen));
            Assert.False(r.Ok, why);
            Assert.Equal(logN, eng.Log.Count, why + ": nothing logged");
            Assert.True(ReferenceEquals(eng.Pending, ms), why + ": the same request stays");
        }
        Rejected(ImmutableArray<int>.Empty, "no sources: the pool can't pay (601.2h)");
        Rejected(ImmutableArray.Create(999), "an option that isn't offered");
        var twice = ms.Options.Select((o, i) => (o, i)).GroupBy(x => x.o.ObjectId).First(g => g.Count() > 1).Select(x => x.i).Take(2).ToImmutableArray();
        Rejected(twice, "one object used twice (one {T})");
        Ok(eng.SubmitDecision(ManaSourcesBot.Respond(ms, null)));
        PayRest(eng);
        TestHelpers.ResolveAll(eng);
        CostModifierTests.Finish(eng);

        // The tapper's own targeted {1},{T} ability: the tapper is never a source for it.
        var eng2 = Board(8405, new[] { TapperId, "grizzly" });
        int tapper2 = Mine(eng2, TapperId), bear = Mine(eng2, "grizzly");
        var pr = Prio(eng2);
        var act = pr.Available.First(x => x.Type == PriorityActionType.ActivateAbility && x.CardObjectId == tapper2 && x.AbilityIndex == 1);
        Ok(eng2.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, act.Type, tapper2, 1)));
        Target(eng2, (AbilityTargetsRequest)eng2.Pending!, bear);
        var ms2 = (ManaSourcesRequest)eng2.Pending!;
        Assert.False(ms2.Options.Any(o => o.ObjectId == tapper2), "the ability's own {T} source is not offered");
        Ok(eng2.SubmitDecision(ManaSourcesBot.Respond(ms2, null)));
        PayRest(eng2);
        TestHelpers.ResolveAll(eng2);
        CostModifierTests.Finish(eng2);
    }

    // ---------------------------------------------------------------- 5. a cast that taps while paying (and its ablation)
    private static void BoltWhilePaying()
    {
        var eng = Board(8406, new[] { "grizzly" }, null, "c_bolt");
        TestHelpers.DrawUntilHas(eng, 0, "c_bolt");
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.Step == TurnStep.Main1 && e.State.Players[0].Mana.Total == 0);
        int bear = Mine(eng, "grizzly"), hid = TestHelpers.HandCardOf(eng, 0, "c_bolt");
        var pr = Prio(eng);
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, hid)));
        var tr = (TargetSelectionRequest)eng.Pending!;
        Ok(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, bear)))));
        if (eng.Pending is ManaSourcesRequest ms)
        {
            Assert.Equal(1, ms.Suggested.Length, "one land pays {W}");
            Assert.True(ms.HandCardId == hid && ms.SourceObjectId == null, "the request names the cast");
            Ok(eng.SubmitDecision(ManaSourcesBot.Respond(ms, null)));
        }
        var mp = (ManaPaymentRequest)eng.Pending!;
        Ok(eng.SubmitDecision(new ManaPaymentResponse(mp.RequestId, 0, null)));
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<DamageDealtEvent>().Any(d => d.RecipientObjectId == bear), "the bolt resolved");
        CostModifierTests.Finish(eng);
    }

    [MtgTest] public static void Test_MP_Cast_TapsWhilePaying() => BoltWhilePaying();

    [MtgTest]
    public static void Test_MP_Ablation_NoSourcesStep_Fails()
    {
        GameEngine.TestMpAblation = GameEngine.MpAblation.NoSourcesStep;
        string? line = null;
        try { BoltWhilePaying(); } catch (Exception ex) { line = ex.Message.Split('\n')[0]; }
        finally { GameEngine.TestMpAblation = GameEngine.MpAblation.None; }
        Assert.True(line != null, "ablation NoSourcesStep: the cast test passed");
        Console.WriteLine("  MP-ABLATION NoSourcesStep: " + line);
    }

    // ---------------------------------------------------------------- 6. activated mana abilities: two mana, a colour choice; 302.6
    [MtgTest]
    public static void Test_MP_SolRing_ColourChoice_SickDork()
    {
        foreach (var pickPrism in new[] { false, true })
        {
            var eng = Board(8407, new[] { "dain_of_the_ancient_halls", "basilisk_collar", "sol_ring", "zorvax_prism" }, new[] { (0, "zorvax_dork") });
            int dain = Mine(eng, "dain_of_the_ancient_halls"), collar = Mine(eng, "basilisk_collar"), ring = Mine(eng, "sol_ring"), prism = Mine(eng, "zorvax_prism");
            // A mana creature that entered this turn (302.6): cast with one land's mana, so the pool is empty again.
            TestHelpers.DrawUntilHas(eng, 0, "zorvax_dork");
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.Step == TurnStep.Main1 && e.State.Players[0].Mana.Total == 0);
            var land = eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == "plateau" && eng.State.Objects[x].ControllerIndex == 0 && !eng.State.Objects[x].Tapped);
            TestHelpers.TapForMana(eng, 0, land);
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "zorvax_dork"));
            TestHelpers.ResolveAll(eng);
            int dork = Mine(eng, "zorvax_dork");
            Assert.Equal(0, eng.State.Players[0].Mana.Total, "setup: the pool is empty again");
            Target(eng, StartEquip(eng, collar), dain);
            var ms = (ManaSourcesRequest)eng.Pending!;
            Assert.False(ms.Options.Any(o => o.ObjectId == dork), "a summoning-sick mana creature is not a source (302.6)");
            Assert.True(ms.Options.Any(o => o.ObjectId == ring && o.Produced.Colorless == 2), "Sol Ring makes two");
            Assert.Equal(5, ms.Options.Count(o => o.ObjectId == prism && o.Choice != null), "the prism: one option per colour");
            Assert.True(ms.Suggested.SequenceEqual(new[] { ms.Options.ToList().FindIndex(o => o.ObjectId == ring) }), "the plan: Sol Ring alone");
            int mark = eng.Log.Count;
            ManaSourcesResponse answer;
            if (!pickPrism) answer = ManaSourcesBot.Respond(ms, null);
            else
            {
                int w = ms.Options.ToList().FindIndex(o => o.ObjectId == prism && o.Choice == ManaColor.White);
                int l = ms.Options.ToList().FindIndex(o => eng.State.Objects[o.ObjectId].DefinitionId == "plateau");
                answer = new ManaSourcesResponse(ms.RequestId, 0, ImmutableArray.Create(w, l));
            }
            Ok(eng.SubmitDecision(answer));
            PayRest(eng);
            var tail = eng.Log.Skip(mark).ToList();
            if (!pickPrism)
            {
                Assert.True(tail.OfType<ManaAbilityActivatedEvent>().Any(e => e.SourceObjectId == ring), "Sol Ring's activation is logged (602.2, 605.3b)");
                Assert.True(tail.OfType<ManaAddedEvent>().Any(e => e.Color == ManaColor.Colorless && e.Amount == 2), "{C}{C}");
                Assert.True(eng.State.Objects[ring].Tapped, "Sol Ring is tapped");
            }
            else
            {
                Assert.True(tail.OfType<ManaAbilityActivatedEvent>().Any(e => e.SourceObjectId == prism), "the prism's activation is logged");
                Assert.True(tail.OfType<ManaAddedEvent>().Any(e => e.Color == ManaColor.White), "the chosen colour, no ManaChoiceRequest");
                Assert.False(eng.State.Objects[ring].Tapped, "Sol Ring untouched");
            }
            TestHelpers.ResolveAll(eng);
            Assert.Equal(dain, EffectHooks.HostOf(eng.State.Objects[collar], eng.State)?.Id, "the Collar is on Dáin");
            CostModifierTests.Finish(eng);
        }
    }

    // ---------------------------------------------------------------- 8. the declared approximation (D68): {T}-only sources
    /// <summary>A mana ability with a mana cost ({1}, {T}: add {C}{C}, Mossfire Valley's shape) is not a source while paying: with it
    /// and one untapped land, real Magic pays Equip {2}, but D68 offers only targets the {T}-only sources pay. Floating first works.</summary>
    [MtgTest]
    public static void Test_MP_OnlyTapOnlySources_FilterFloatsFirst()
    {
        var eng = Board(8408, new[] { "dain_of_the_ancient_halls", "dwarven_mauler", "basilisk_collar", FilterId });
        int dain = Mine(eng, "dain_of_the_ancient_halls"), mauler = Mine(eng, "dwarven_mauler"), collar = Mine(eng, "basilisk_collar"), filter = Mine(eng, FilterId);
        // Leave one plateau untapped: tap the others now; their mana empties before the second main phase (106.4).
        var lands = eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == "plateau" && eng.State.Objects[x].ControllerIndex == 0 && !eng.State.Objects[x].Tapped).ToList();
        foreach (var l in lands.Skip(1)) TestHelpers.TapForMana(eng, 0, l);
        LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest { PlayerIndex: 0 } && e.State.Stack.IsEmpty && e.State.ActivePlayer == 0 && e.State.Step == TurnStep.Main2);
        Assert.Equal(0, eng.State.Players[0].Mana.Total, "setup: the pool emptied");
        var tr = StartEquip(eng, collar);
        Assert.True(tr.Options.Any(o => o.Id == mauler), "Mauler (free) is offered");
        Assert.True(tr.Options.Any(o => o.Id == dain), "O-50 (601.2c): Dáin is offered, a legal target");
        var refused = eng.SubmitDecision(new AbilityTargetsResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, dain))));
        Assert.False(refused.Ok, "D68: the {1},{T} source is not used while paying, so Dáin's total is refused at its choice");
        Assert.True(ReferenceEquals(eng.Pending, tr), "the same target request stays");
        Target(eng, tr, mauler);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(mauler, EffectHooks.HostOf(eng.State.Objects[collar], eng.State)?.Id, "the Collar is on Mauler");
        // Floated first at priority (the last land pays the filter's {1}), {C}{C} pays a later Equip onto Dáin.
        TestHelpers.TapForMana(eng, 0, lands[0]);
        var pr = Prio(eng);
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, filter, 0)));
        PayRest(eng);
        TestHelpers.AutoHandleNonPriority(eng);
        Assert.Equal(2, eng.State.Players[0].Mana.Colorless, "setup: {C}{C} floating");
        var tr2 = StartEquip(eng, collar);
        Assert.True(tr2.Options.Any(o => o.Id == dain), "with {C}{C} floating, Dáin is offered");
        Target(eng, tr2, dain);
        Assert.False(eng.Pending is ManaSourcesRequest, "the pool pays");
        PayRest(eng);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(dain, EffectHooks.HostOf(eng.State.Objects[collar], eng.State)?.Id, "the Collar is on Dáin");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- 9. 0.3.36: F2-F4 of ENGINE-2026-12-10-9907b3c-review
    /// <summary>F2, rewritten for D94: Bolt {W} at Ward Mage asks for {W} while casting (601.2f: ward is no cost); its ward {2} is then paid from
    /// untapped lands as it resolves (605.3a, 608.2g).</summary>
    [MtgTest]
    public static void Test_MP_Cast_WardOnTarget_TapsWhilePaying()
    {
        var eng = CostModifierTests.SetupWith(Db(), "plateau", 2, 8409, new[] { (1, new[] { "ward_mage" }) }, Array.Empty<(int, string)>(), "c_bolt");
        TestHelpers.DrawUntilHas(eng, 0, "c_bolt");
        int Lands() => eng.State.Battlefield.Count(x => eng.State.Objects[x].DefinitionId == "plateau" && eng.State.Objects[x].ControllerIndex == 0);
        for (int turn = 0; turn < 8 && Lands() < 3; turn++)
        {
            int tl = eng.State.TurnNumber;
            LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > tl && e.State.Step == TurnStep.Main1);
            if (TestHelpers.HandCardOf(eng, 0, "plateau") is int pl && pl >= 0) TestHelpers.PlayLand(eng, 0, pl);
        }
        int t0 = eng.State.TurnNumber;
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1 && e.State.Players[0].Mana.Total == 0);
        int mage = eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == "ward_mage"), hid = TestHelpers.HandCardOf(eng, 0, "c_bolt");
        int untapped = eng.State.Battlefield.Count(x => eng.State.Objects[x].DefinitionId == "plateau" && eng.State.Objects[x].ControllerIndex == 0 && !eng.State.Objects[x].Tapped);
        Assert.True(untapped >= 3, $"setup: three untapped lands ({untapped})");
        var pr = Prio(eng);
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, hid)));
        var tr = (TargetSelectionRequest)eng.Pending!;
        Ok(eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, mage)))));
        var ms = (ManaSourcesRequest)eng.Pending!;
        Assert.Equal(ManaCost.Parse("{W}"), ms.Cost, "the locked total is the spell's own (601.2f)");
        Assert.Equal(1, ms.Suggested.Length, "one land");
        Ok(eng.SubmitDecision(ManaSourcesBot.Respond(ms, null)));
        PayRest(eng);
        while (eng.Pending is PriorityActionRequest pass) Ok(eng.SubmitDecision(new PriorityActionResponse(pass.RequestId, pass.PlayerIndex, PriorityActionType.Pass)));
        var ask = (OptionalEffectRequest)eng.Pending!;
        Assert.Equal((0, "{2}"), (ask.PlayerIndex, ask.Cost?.ToString()), "the bolt's controller is asked to pay ward {2}");
        Ok(eng.SubmitDecision(new OptionalEffectResponse(ask.RequestId, 0, true)));
        var ws = (ManaSourcesRequest)eng.Pending!;
        Assert.True(ws.SourceStackId != null && ws.Suggested.Length == 2, "two more lands, tapped as the ward resolves");
        Ok(eng.SubmitDecision(ManaSourcesBot.Respond(ws, null)));
        TestHelpers.ResolveAll(eng);
        Assert.True(eng.Log.OfType<DamageDealtEvent>().Any(d => d.RecipientObjectId == mage), "the bolt resolved and hit Ward Mage");
        CostModifierTests.Finish(eng);
    }

    /// <summary>F3: an untargeted activated ability the pool can't pay ({1}: draw a card) is activated and paid by tapping a
    /// land while paying (601.2g via 602.2b), like a targeted one.</summary>
    private static void UntargetedWhilePaying()
    {
        var eng = Board(8410, new[] { "zorvax_harp" });
        int harp = Mine(eng, "zorvax_harp");
        var pr = Prio(eng);
        var a = pr.Available.Single(x => x.Type == PriorityActionType.ActivateAbility && x.CardObjectId == harp);
        Assert.True(!a.Payable && a.Affordable, "offered: the pool can't pay, the lands can");
        int hand = eng.State.Players[0].Hand.Length;
        Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, a.Type, harp, a.AbilityIndex)));
        var ms = (ManaSourcesRequest)eng.Pending!;
        Assert.Equal(ManaCost.Parse("{1}"), ms.Cost, "the locked total");
        Ok(eng.SubmitDecision(ManaSourcesBot.Respond(ms, null)));
        PayRest(eng);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(hand + 1, eng.State.Players[0].Hand.Length, "drew a card");
        CostModifierTests.Finish(eng);
    }

    [MtgTest] public static void Test_MP_Untargeted_TapsWhilePaying() => UntargetedWhilePaying();

    [MtgTest]
    public static void Test_MP_Ablation_PoolOnlyUntargeted_Fails()
    {
        GameEngine.TestMpAblation = GameEngine.MpAblation.PoolOnlyUntargeted;
        string? line = null;
        try { UntargetedWhilePaying(); } catch (Exception ex) { line = ex.Message.Split('\n')[0]; }
        finally { GameEngine.TestMpAblation = GameEngine.MpAblation.None; }
        Assert.True(line != null, "ablation PoolOnlyUntargeted: the untargeted test passed");
        Console.WriteLine("  MP-ABLATION PoolOnlyUntargeted: " + line);
    }

    /// <summary>F4 (302.6): a land creature that came under its controller's control this turn is not a mana source, at priority
    /// or while paying. Ablation (no 302.6 check for mana) fails it.</summary>
    private static void SickLandCreature(bool ablate = false)
    {
        var eng = Board(8411, new[] { "dain_of_the_ancient_halls", "basilisk_collar" }, new[] { (0, ArborId) });
        if (ablate) eng.TestManaSickAblation = GameEngine.ManaSickAblation.NoCheck;
        int dain = Mine(eng, "dain_of_the_ancient_halls"), collar = Mine(eng, "basilisk_collar");
        TestHelpers.DrawUntilHas(eng, 0, ArborId);
        LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.Step == TurnStep.Main1 && e.State.Players[0].Mana.Total == 0
            && e.State.ActivePlayer == 0);
        TestHelpers.PlayLand(eng, 0, TestHelpers.HandCardOf(eng, 0, ArborId));
        int arbor = Mine(eng, ArborId);
        Assert.False(Prio(eng).Available.Any(x => x.CardObjectId == arbor && x.Type is PriorityActionType.ActivateManaAbility or PriorityActionType.ActivateAbility),
            "302.6: not offered at priority");
        Target(eng, StartEquip(eng, collar), dain);
        var ms = (ManaSourcesRequest)eng.Pending!;
        Assert.False(ms.Options.Any(o => o.ObjectId == arbor), "302.6: a summoning-sick land creature is not a source while paying");
        Ok(eng.SubmitDecision(ManaSourcesBot.Respond(ms, null)));
        PayRest(eng);
        TestHelpers.ResolveAll(eng);
        Assert.Equal(dain, EffectHooks.HostOf(eng.State.Objects[collar], eng.State)?.Id, "the Collar is on Dáin");
        CostModifierTests.Finish(eng);
    }

    [MtgTest] public static void Test_MP_SickLandCreature_NotASource() => SickLandCreature();

    [MtgTest]
    public static void Test_MP_Ablation_SickLandCreature_Fails()
    {
        string? line = null;
        try { SickLandCreature(ablate: true); } catch (Exception ex) { line = ex.Message.Split('\n')[0]; }
        Assert.True(line != null, "ablation NoCheck: the land-creature test passed");
        Console.WriteLine("  MP-ABLATION ManaSick NoCheck: " + line);
    }
}
