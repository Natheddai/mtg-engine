using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Tokens from triggered abilities (0.3.27, schema v0.20, ruling 708cf4d items 2-3; milestone 1 slice 3): `createToken` in
/// a triggered ability (its `colors` give the token its colours, 111.3, R-2), a token with its own abilities (111.3: the creating
/// effect defines the token's text; the same ability list a card has, D59), and the effect `sacrifice` on the ability's own source
/// (701.21a). Vrondiss's enrage without its "you may" and its d20 (later slices): "Whenever this creature is dealt damage, create a
/// 5/4 red and green Dragon Spirit creature token with flying and 'When this token deals damage, sacrifice it.'"</summary>
public static class TokenTriggerTests
{
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private const string SacSelf = "{\"node\":\"sacrifice\",\"target\":{\"self\":true}}";
    private static string Trig(string on, string effect) => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"" + on + "\",\"source\":{\"self\":true}},\"effects\":[" + effect + "]}";
    private static string Creature(string id, string subtypes, int p, int t, string abilities = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[" + subtypes + "],"
           + "\"power\":" + p + ",\"toughness\":" + t + (abilities == "" ? "" : ",\"abilities\":[" + abilities + "]") + "}";
    internal static readonly string DragonSpirit = "{\"node\":\"createToken\",\"name\":\"Dragon Spirit\",\"types\":[\"Creature\"],\"subtypes\":[\"Dragon\",\"Spirit\"],"
        + "\"power\":5,\"toughness\":4,\"colors\":[\"R\",\"G\"],\"keywords\":[\"flying\"],\"target\":" + You + ",\"abilities\":[" + Trig("dealsDamage", SacSelf) + "]}";
    internal static readonly string Vrondiss = Creature("tt_vrondiss", "\"Dragon\"", 5, 6, Trig("isDealtDamage", DragonSpirit));
    // "When this creature attacks, sacrifice it." (a card's own "sacrifice ~": the effect is general, not token-only)
    private static readonly string Kamikaze = Creature("tt_kamikaze", "\"Goblin\"", 3, 1, Trig("attacks", SacSelf));
    // "Whenever this creature attacks, create a 1/1 white Soldier token for each creature you control." (a computed count, 608.2h)
    private static readonly string Captain = Creature("tt_captain", "\"Soldier\"", 2, 2, Trig("attacks",
        "{\"node\":\"createToken\",\"name\":\"Soldier\",\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"],\"power\":1,\"toughness\":1,\"colors\":[\"W\"],"
        + "\"count\":{\"kind\":\"count\",\"of\":{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}},\"target\":" + You + "}"));
    private static readonly string Bear = Creature("tt_bear", "\"Bear\"", 2, 2);
    internal static readonly string[] All = { Vrondiss, Kamikaze, Captain, Bear };
    internal static string Doc(params string[] cards) => "{\"schemaVersion\":\"0.20\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static CardDatabase Build()
    {
        var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(CostModifierTests.Doc(CostModifierTests.Fetch)).All) merged[d.Id] = d;
        foreach (var d in DslLoader.LoadFromJson(Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        foreach (var d in HTests.FuzzLoad()) merged[d.Id] = d; // Plateau
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Setup(CardDatabase db, ulong seed, params (int P, string[] Perms)[] boards)
        => CostModifierTests.SetupWith(db, 2, seed, boards, Array.Empty<(int, string)>());
    private static int One(GameEngine eng, int p, string id)
        => eng.State.Battlefield.Single(x => eng.State.Objects[x].DefinitionId == id && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p);
    private static int[] Tokens(GameEngine eng, int p) => eng.State.Battlefield.Where(x => eng.State.Objects[x].IsToken
        && EffectHooks.DerivedController(eng.State.Objects[x], eng.State, eng.Cards) == p).ToArray();
    private static void Combat(GameEngine eng, int attacker, int[] attackers, (int Blocker, int Attacker)[] blocks)
    {
        var dar = TestHelpers.SetupAttack(eng, attacker);
        var a = attackers.Select(id => new AttackAssignment(id, 1 - attacker)).ToImmutableArray();
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, attacker, a)));
        TestHelpers.FinishCombat(eng, _ => blocks.Select(b => new BlockAssignment(b.Blocker, b.Attacker)).ToImmutableArray());
        TestHelpers.ResolveAll(eng);
    }
    private static void Fails(Action run, string what)
    {
        try { run(); }
        catch (Exception ex) { Console.WriteLine($"  {what}: {ex.Message.Split('\n')[0]}"); return; }
        Assert.Fail(what + ": the ablated run passed");
    }

    /// <summary>The ruling's scenario: Vrondiss attacks and a 2/2 blocks it; it is dealt damage, so a 5/4 red and green Dragon Spirit
    /// with flying appears under its controller (111.2, 111.3). Next turn the token attacks, deals combat damage to the opponent, its
    /// own "when this token deals damage" triggers (logged like a card's: source = the token), and it is sacrificed (701.21a): it
    /// goes to the graveyard and ceases to exist (111.7, 704.5d). Ablations: token colours ignored (`IgnoreTokenColors`), the
    /// token's abilities dropped (`TokenAbilitiesDropped`), the sacrifice doing nothing.</summary>
    [MtgTest]
    public static void Test_TT_Vrondiss_DragonSpirit_AttacksAndIsSacrificed()
    {
        void Run(string ablate)
        {
            var saved = DslLoader.TestDLoaderAblation;
            if (ablate == "colors") DslLoader.TestDLoaderAblation = DslLoader.DLoaderAblation.IgnoreTokenColors;
            if (ablate == "abilities") DslLoader.TestDLoaderAblation = DslLoader.DLoaderAblation.TokenAbilitiesDropped;
            CardDatabase db;
            try { db = Build(); } finally { DslLoader.TestDLoaderAblation = saved; }
            var eng = Setup(db, 9301, (0, new[] { "tt_vrondiss" }), (1, new[] { "tt_bear" }));
            if (ablate == "sacrifice") eng.TestSacrificeDoesNothing = true;
            try
            {
                int v = One(eng, 0, "tt_vrondiss"), bear = One(eng, 1, "tt_bear");
                Combat(eng, 0, new[] { v }, new[] { (bear, v) });
                var toks = Tokens(eng, 0);
                Assert.Equal(1, toks.Length, "one Dragon Spirit token");
                var tok = eng.State.Objects[toks[0]];
                var tdef = eng.Cards.Get(tok.DefinitionId);
                Assert.Equal("Dragon Spirit", tdef.Name, "name");
                Assert.Equal(5, EffectHooks.FullPower(tok, eng.State, eng.Cards), "power");
                Assert.Equal(4, EffectHooks.FullToughness(tok, eng.State, eng.Cards), "toughness");
                Assert.Equal("G,R", string.Join(",", EffectHooks.EffectiveColors(tok, eng.State, eng.Cards).OrderBy(c => c)), "111.3: red and green (layer 5 reads the token's colours)");
                Assert.True(EffectHooks.HasKeyword(tok, Keywords.Flying, eng.State, eng.Cards), "flying");
                Assert.Equal("Dragon,Spirit", string.Join(",", (tdef.Subtypes ?? new List<string>()).OrderBy(c => c)), "subtypes");
                int tid = tok.Id, mark = eng.Log.Count, l1 = eng.State.Players[1].Life;
                Combat(eng, 0, new[] { tid }, Array.Empty<(int, int)>());
                Assert.Equal(l1 - 5, eng.State.Players[1].Life, "the token dealt 5 combat damage");
                var q = eng.Log.Skip(mark).OfType<TriggerQueuedEvent>().Where(e => e.Trigger.DefinitionId == tdef.Id).ToList();
                Assert.Equal(1, q.Count, "the token's own trigger, logged like a card's (I7)");
                Assert.Equal(tid, q[0].Trigger.SourceObjectId, "its source is the token");
                Assert.True(eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == tid && m.FromZone == Zone.Battlefield && m.Reason == "sacrificed"),
                    "701.21a: sacrificed (moved to the graveyard)");
                Assert.False(eng.State.Battlefield.Contains(tid), "it left the battlefield");
                Assert.Equal(0, Tokens(eng, 0).Length, "111.7: no token remains");
                if (ablate == "") CostModifierTests.Finish(eng);
            }
            finally { eng.TestSacrificeDoesNothing = false; }
        }
        Run("");
        Fails(() => Run("colors"), "ablation IgnoreTokenColors");
        Fails(() => Run("abilities"), "ablation TokenAbilitiesDropped");
        Fails(() => Run("sacrifice"), "ablation TestSacrificeDoesNothing");
    }

    /// <summary>"Sacrifice it" is general: a card's own attack trigger sacrifices the card (701.21a), to its owner's graveyard.</summary>
    [MtgTest]
    public static void Test_TT_CardSacrificesItself()
    {
        var eng = Setup(Build(), 9302, (0, new[] { "tt_kamikaze" }));
        int k = One(eng, 0, "tt_kamikaze");
        Combat(eng, 0, new[] { k }, Array.Empty<(int, int)>());
        Assert.False(eng.State.Battlefield.Contains(k), "sacrificed");
        Assert.True(eng.State.Players[0].Graveyard.Any(g => eng.State.Objects[g].DefinitionId == "tt_kamikaze"), "in its owner's graveyard");
        CostModifierTests.Finish(eng);
    }

    /// <summary>A triggered token count is read when the ability resolves (608.2h): the attacking Captain and a Bear make two Soldiers.</summary>
    [MtgTest]
    public static void Test_TT_TriggeredTokenCount_IsComputedAtResolution()
    {
        var eng = Setup(Build(), 9303, (0, new[] { "tt_captain", "tt_bear" }));
        Combat(eng, 0, new[] { One(eng, 0, "tt_captain") }, Array.Empty<(int, int)>());
        var toks = Tokens(eng, 0);
        Assert.Equal(2, toks.Length, "two creatures when it resolved");
        Assert.Equal("W", string.Join(",", EffectHooks.EffectiveColors(eng.State.Objects[toks[0]], eng.State, eng.Cards)), "white");
        CostModifierTests.Finish(eng);
    }

    // ---------------------------------------------------------------- loader, versions, oracle
    private static string A(string ability) => Creature("t", "\"Bear\"", 1, 1, ability);
    private const string Plain = "{\"node\":\"createToken\",\"name\":\"Bear\",\"types\":[\"Creature\"],\"power\":2,\"toughness\":2,\"target\":" + You + "}";

    private static string PlainWith(string abilities) => Plain[..^1] + ",\"abilities\":" + abilities + "}";

    [MtgTest]
    public static void Test_TT_Loader_VersionsShapesAndOracle()
    {
        foreach (var c in All) CostModifierTests.OracleAgrees(c, "0.20", DslLoader.LoadFromJson(Doc(c)).All.First(d => d.Id == System.Text.Json.JsonDocument.Parse(c).RootElement.GetProperty("id").GetString()));
        void Rej(string card, string cause, string part, string v = "0.20") => CostModifierTests.Rejected(card, cause, part, v);
        void Ok(string card, string v = "0.20")
        {
            var d = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + v + "\",\"cards\":[" + card + "]}").All.First(x => x.Id == "t");
            CostModifierTests.OracleAgrees(card, v, d);
            Assert.True(d.Supported, card + ": " + d.UnsupportedReason);
        }
        // I13: a v0.19 file keeps its verdicts and causes.
        Rej(A(Trig("attacks", Plain)), RejectionCauses.Unimplemented, "effect node 'createToken' not implemented in a triggered", "0.19");
        Rej(A(Trig("attacks", SacSelf)), RejectionCauses.Vocabulary, "effect node 'sacrifice' unknown", "0.19");
        Rej(A(Trig("isDealtDamage", DragonSpirit)), RejectionCauses.Structure, "unknown field 'abilities'", "0.19");
        // v0.20: accepted.
        Ok(A(Trig("attacks", Plain)));
        Ok(A(Trig("dies", DragonSpirit)));
        Ok("{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"{1}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"none\",\"effects\":[" + DragonSpirit + "]}}"); // a spell's token too
        // v0.20: named rejections.
        Rej(A(Trig("attacks", "{\"node\":\"sacrifice\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}")), RejectionCauses.Constraint, "not an implemented shape");
        Rej(A(Trig("attacks", Plain.Replace(You, "{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"player\"}"))), RejectionCauses.Constraint, "not an implemented shape");
        Rej(A(Trig("attacks", PlainWith("[{\"kind\":\"bogus\"}]"))), RejectionCauses.Vocabulary, "ability kind 'bogus' unknown");
        Rej(A(Trig("attacks", PlainWith("{}"))), RejectionCauses.Structure, "'abilities' must be an array");
        Rej("{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"{1}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"none\",\"effects\":[" + SacSelf + "]}}",
            RejectionCauses.Slot, "effect node 'sacrifice' not legal in a spell");
        // The token's ability is judged like a card's: an unimplemented token ability rejects the card.
        Rej(A(Trig("attacks", PlainWith("[" + Trig("attacks", "{\"node\":\"attach\",\"attachment\":{\"self\":true},\"to\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}") + "]"))),
            RejectionCauses.Unimplemented, "effect node 'attach' not implemented in a triggered");
        // The oracle agrees on every trigger effect node, v0.19 and v0.20.
        foreach (var ver in new[] { "0.19", "0.20" })
            foreach (var eff in new[] { Plain, SacSelf, DragonSpirit, "{\"node\":\"sacrifice\",\"target\":" + You + "}" })
                foreach (var on in new[] { "attacks", "dies", "isDealtDamage" })
                {
                    string card = A(Trig(on, eff));
                    CostModifierTests.OracleAgrees(card, ver, DslLoader.LoadFromJson("{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + card + "]}").All.First(x => x.Id == "t"));
                }
    }

    [MtgTest]
    public static void Test_TT_CheckCard_And_Describe()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(CheckCard.RunJson(Doc(Vrondiss, Kamikaze, Captain)));
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            Assert.Equal("pass", r.GetProperty("outcome").GetString(), r.GetProperty("card").GetString() + ": " + r.GetProperty("reason").GetString());
        var defs = DslLoader.LoadFromJson(Doc(Vrondiss)).All.ToList();
        Assert.Contains(Describe.Card(defs.First(d => d.Id == "tt_vrondiss")), "Whenever tt_vrondiss is dealt damage, create a token");
        Assert.Contains(Describe.Card(defs.First(d => d.Name == "Dragon Spirit")), "Whenever Dragon Spirit deals damage, sacrifice it");
    }
}
