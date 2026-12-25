using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>What AttachCreatedTests, UnblockedTests and GoadTests share (D105): the three cards from data/shapes/combat-*.json, made-up "z_" cards, and playing one combat step by step.</summary>
internal static class CombatCards
{
    internal const string Dain = "dain_ironfoot", Vigilantes = "dwarven_vigilantes", Gloin = "gloin_dwarf_emissary", Axe = Dain + "::token::0", Helm = "helm_of_the_host", Bear = "z_two", Prison = "b4_prison";
    internal static readonly string[] Files = { "combat-dain-ironfoot", "combat-dwarven-vigilantes", "combat-gloin-dwarf-emissary" };
    internal static string C(string id, string types, string cost, string more) => PayXTests.C(id, types, cost, more);
    internal static string Body(string subtypes, int p, int t, string more = "") => PayXTests.Body(subtypes, p, t, more);
    internal const string Strike = "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacksUnblocked\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"damage\",\"optional\":true,\"amount\":{\"kind\":\"statOf\",\"of\":\"source\",\"stat\":\"power\"},"
        + "\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}},{\"node\":\"assignNoCombatDamage\",\"target\":{\"self\":true},\"duration\":\"untilEndOfTurn\",\"ifYouDid\":true}]}";
    internal static string Gain(string on, string source, int n) => "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"" + on + "\",\"source\":" + source + "},\"effects\":[{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}";
    private static readonly string[] Extra =
    {
        C(Bear, "Creature", "{1}", Body("Bear", 2, 2)), C("z_wall", "Creature", "{1}", Body("Wall", 0, 5, ",\"keywords\":[\"defender\"]")), C("z_big", "Creature", "{1}", Body("Ogre", 5, 5)),
        C("z_double", "Creature", "{1}", Body("Dwarf", 2, 2, ",\"keywords\":[\"double_strike\",\"trample\"],\"abilities\":[" + Strike + "]")),
        C("z_first", "Creature", "{1}", Body("Dwarf", 2, 2, ",\"keywords\":[\"first_strike\"],\"abilities\":[" + Strike + "]")),
        C("z_many", "Creature", "{1}", Body("Dwarf", 3, 3, ",\"abilities\":[" + Gain("attacksUnblocked", "{\"self\":true}", 1) + ",{\"kind\":\"keyword\",\"keyword\":\"myriad\"}]")), // its tokens enter attacking
        C("z_watch", "Enchantment", "{1}", ",\"abilities\":[" + Gain("attacksUnblocked", "{\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}", 1) + "]"),
        C("z_rock2", "Artifact", "{1}", ""), C("z_elder", "Artifact Creature", "{1}", ",\"supertypes\":[\"Legendary\"]" + Body("Golem", 1, 1)),
        C("z_no", "Instant", "", ",\"manaCost\":\"{0}\",\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"counter\",\"target\":{\"mode\":\"target\",\"of\":\"spell\"}}]}"),
        C("z_legend_land", "Land", "", ",\"supertypes\":[\"Legendary\"]"), C("z_stick", "Artifact", "{1}", ",\"subtypes\":[\"Equipment\"],\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{1}\"}]}]"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = CopyTokenTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in Files.Select(AuraTests.Shape).Append("{\"schemaVersion\":\"0.46\",\"cards\":[" + string.Join(",", Extra.Append(Batch4AttackCostTests.Prison)) + "]}").SelectMany(j => DslLoader.LoadFromJson(j).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }

    /// <summary>Player 0's first main phase; everything listed has been there since before this turn (302.6). Player 0 has six Plateaus.</summary>
    internal static GameEngine Game(ulong seed, int players, (int P, string Id)[] perms, params string[] spells)
    {
        var eng = BoardOn(Db(), seed, Enumerable.Range(0, players).Select(p => p == 0 ? 6 : 0).ToArray(), perms, spells); Rested(eng); return eng;
    }
    /// <summary>Player 0's next turn begins, so what is there may attack.</summary>
    internal static void Rested(GameEngine eng) { int t = eng.State.TurnNumber; LeaveForced.Until(eng, e => LeaveForced.PriorityFor(e, 0, true) && e.State.TurnNumber > t); }

    internal static DeclareAttackersRequest Declares(GameEngine eng, int p) { int t = eng.State.TurnNumber; LeaveForced.Until(eng, e => e.Pending is DeclareAttackersRequest q && q.PlayerIndex == p); return (DeclareAttackersRequest)eng.Pending!; }
    internal static SubmitResult Attack(GameEngine eng, int p, params (int Id, int Player)[] with)
        => eng.SubmitDecision(new DeclareAttackersResponse(Declares(eng, p).RequestId, p, with.Select(a => new AttackAssignment(a.Id, a.Player)).ToImmutableArray()));
    internal static void Attacks(GameEngine eng, int p, params (int Id, int Player)[] with) => Ok(Attack(eng, p, with));
    /// <summary>The next blocks asked of that player (nobody else blocks).</summary>
    internal static void Blocks(GameEngine eng, int p, params (int Blocker, int Attacker)[] with)
    {
        LeaveForced.Until(eng, e => e.Pending is DeclareBlockersRequest q && q.PlayerIndex == p);
        Ok(eng.SubmitDecision(new DeclareBlockersResponse(((DeclareBlockersRequest)eng.Pending!).RequestId, p, with.Select(b => new BlockAssignment(b.Blocker, b.Attacker)).ToImmutableArray())));
    }
    /// <summary>A trigger asks its controller for a target (603.3d): this one.</summary>
    internal static AbilityTargetsRequest Target(GameEngine eng, int id)
    {
        LeaveForced.Until(eng, e => e.Pending is AbilityTargetsRequest); var q = (AbilityTargetsRequest)eng.Pending!;
        Ok(eng.SubmitDecision(new AbilityTargetsResponse(q.RequestId, q.PlayerIndex, ImmutableArray.Create(new Target(TargetType.Permanent, id))))); return q;
    }
    /// <summary>"You may" is asked, and answered.</summary>
    internal static void May(GameEngine eng, bool yes)
    {
        var was = TestHelpers.AutoOptionalUse; TestHelpers.AutoOptionalUse = null;
        try { LeaveForced.Until(eng, e => e.Pending is OptionalEffectRequest); } finally { TestHelpers.AutoOptionalUse = was; }
        var q = (OptionalEffectRequest)eng.Pending!; Ok(eng.SubmitDecision(new OptionalEffectResponse(q.RequestId, q.PlayerIndex, yes)));
    }
    internal static void Settle(GameEngine eng) => LeaveForced.Until(eng, e => e.State.Stack.IsEmpty && e.State.QueuedTriggers.IsEmpty && e.Pending is PriorityActionRequest or DeclareAttackersRequest);
    internal static void At(GameEngine eng, TurnStep step, int turn = 0) => LeaveForced.Until(eng, e => e.State.Step == step && (turn == 0 || e.State.TurnNumber == turn) && e.State.Stack.IsEmpty && e.State.QueuedTriggers.IsEmpty && e.Pending is PriorityActionRequest);
    internal static void OnStack(GameEngine eng, string source) => LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest && e.State.Stack.Any(i => i.DefinitionId == source));
    internal static void Attach(GameEngine eng, int what, int to) => eng.TestFact(new AttachedEvent(0, what, null, new Target(TargetType.Permanent, to), "test", null));
    internal static void Steal(GameEngine eng, int id, int by) => eng.TestCreateEffect((n, seq) => new ContinuousEffectEntry(n, id, O(eng, id).DefinitionId, "setController", 0, 0, "", "indefinite", null, false, seq, Origin: "resolution",
        AffectedIds: ImmutableArray.Create(id), ControllerPlayer: by, CreatedTurn: eng.State.TurnNumber));
    internal static int Life(GameEngine eng, int p) => eng.State.Players[p].Life;
    internal static bool Has(GameEngine eng, int id, string kw) => EffectHooks.HasKeyword(O(eng, id), kw, eng.State, eng.Cards);
    internal static int? Host(GameEngine eng, int id) => EffectHooks.HostOf(O(eng, id), eng.State)?.Id;
    internal static List<int> Tokens(GameEngine eng, string id, int p = 0) => All(eng, id, p).Where(x => O(eng, x).IsToken).ToList();

    /// <summary>Loads and passes the card check without a gap, says every one of these parts, agrees with the oracle, and is refused under the version before the one its file names.</summary>
    internal static void LoadsAndSays(string file, params string[] parts)
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); string json = AuraTests.Shape(file), r = CheckCard.RunJson(json), says = Describe.Card(DslLoader.LoadFromJson(json).All.First(), DslLoader.LoadFromJson(json));
        Assert.True(r.Contains("\"pass\"", StringComparison.Ordinal) && !r.Contains("not driven", StringComparison.Ordinal), $"{file}: {r}");
        var doc = System.Text.Json.JsonDocument.Parse(json).RootElement; string card = doc.GetProperty("cards")[0].GetRawText(), v = doc.GetProperty("schemaVersion").GetString()!, before = "0." + (int.Parse(v[2..]) - 1);
        Assert.True(oracle.Check(card, v).Supported && !oracle.Check(card, before).Supported && !DslLoader.LoadFromJson(json.Replace($"\"{v}\"", $"\"{before}\"")).All.First().Supported, $"{file}: from v{v}");
        foreach (var part in parts) Assert.True(says.Contains(part, StringComparison.Ordinal), $"{file} says: {part}\n{says}");
    }
    /// <summary>Each of these abilities, on a creature, is refused by the loader and by the oracle, and the first with that reason somewhere in its text.</summary>
    internal static void Refused(params (string What, string Ability)[] cases)
    {
        var oracle = new ManifestOracle(DslCapabilities.ToJson()); var wrong = new List<string>();
        foreach (var (what, ability) in cases)
        {
            string card = C("z_miss", "Creature", "{1}", Body("Dwarf", 2, 2, ",\"abilities\":[" + ability + "]")); bool loads = DslLoader.LoadFromJson("{\"schemaVersion\":\"" + DslVersion.Supported + "\",\"cards\":[" + card + "]}").All.First().Supported, says = oracle.Check(card, DslVersion.Supported).Supported;
            if (loads || says) wrong.Add($"{what}: loader {loads}, oracle {says}");
        }
        Assert.True(wrong.Count == 0, "accepted: " + string.Join("; ", wrong));
    }
}
