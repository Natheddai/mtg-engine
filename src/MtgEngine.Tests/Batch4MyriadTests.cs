using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>Batch 4 myriad (0.3.42, schema v0.28, walkthrough 2026-12-17-batch4 §9; 702.116a, 707.2, 508.4, card rulings 2015-11-04).
/// Blade of Selves: "Equipped creature has myriad." A granted keyword ability expands to its triggered ability; on resolution the
/// controller is asked once per opponent other than the defending player, in turn order; each yes makes a tapped token copy attacking
/// that opponent (AttackerAddedEvent, never declared: no attack triggers); a delayed trigger exiles them at end of combat. Every
/// scenario: ValidateState + replay-from-log equality.</summary>
public static class Batch4MyriadTests
{
    private const string V = Batch4DamageTests.V;
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private static string Card(string id, string cost, string types, string body)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[" + types + "]," + body + "}";
    internal static readonly string Blade = Card("b4_blade", "{2}", "\"Artifact\"", "\"subtypes\":[\"Equipment\"],\"abilities\":["
        + "{\"kind\":\"static\",\"static\":\"grantAbility\",\"affected\":{\"of\":\"permanent\",\"relation\":\"host\"},\"duration\":\"whileSourceRemains\",\"ability\":{\"kind\":\"keyword\",\"keyword\":\"myriad\"}},"
        + "{\"kind\":\"keyword\",\"keyword\":\"equip\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}]}]");
    /// <summary>A 2/2 with "Whenever this creature attacks, you gain 1 life": its copies were never declared, so they never trigger it.</summary>
    internal static readonly string Bear = Card("b4_mbear", "{2}", "\"Creature\"", "\"power\":2,\"toughness\":2,\"abilities\":["
        + "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":" + You + "}]}]");
    internal static readonly string[] All = { Blade, Bear };

    private static CardDatabase? _db;
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = CostModifierTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(Batch4DamageTests.Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static List<int> Mine(GameEngine eng, string id, int owner)
        => eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].OwnerIndex == owner).ToList();

    private sealed record Run(GameEngine Eng, int Attacker, List<AttackerAddedEvent> Added, List<OptionalEffectRequest> Asked,
        int[] Loss, int Gain, bool TokensAtEndOfCombat, int TokensAfter);

    /// <summary>Seat 0 equips <paramref name="blades"/> Blades to its 2/2 and attacks seat 1 with it; myriad questions are answered
    /// from <paramref name="answers"/> (then yes); <paramref name="leaveAt"/> = (seat asked about, seat that leaves) makes that seat
    /// leave while that question waits. Runs to seat 0's next turn.</summary>
    private static Run Play(ulong seed, int players, int blades, bool[]? answers = null, (int AskedFor, int Leaver)? leaveAt = null)
    {
        var board = new[] { "b4_mbear" }.Concat(Enumerable.Repeat("b4_blade", blades)).ToArray(); // the creature first: the last card fetched entered this turn
        var eng = CostModifierTests.SetupWith(Db(), players, seed, new[] { (0, board) }, Array.Empty<(int, string)>());
        int att = Mine(eng, "b4_mbear", 0)[0];
        foreach (var b in Mine(eng, "b4_blade", 0))
        {
            ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, b, 0, target: att), "equip");
            TestHelpers.ResolveAll(eng);
        }
        var life = eng.State.Players.Select(p => p.Life).ToArray();
        int turn = eng.State.TurnNumber, from = eng.Log.Count;
        var asked = new List<OptionalEffectRequest>();
        var script = new Queue<bool>(answers ?? Array.Empty<bool>());
        bool tokensAtEoc = false, left = false;
        for (int i = 0; i < 3000 && eng.State.TurnNumber == turn && !eng.State.IsGameOver; i++)
        {
            if (eng.State.Step == TurnStep.EndOfCombat && eng.Log.Skip(from).OfType<AttackerAddedEvent>().Any())
                tokensAtEoc |= eng.Log.Skip(from).OfType<AttackerAddedEvent>().Any(a => eng.State.Battlefield.Contains(a.AttackerId));
            switch (eng.Pending)
            {
                case DeclareAttackersRequest dar when dar.PlayerIndex == 0:
                    bool can = dar.LegalAttackers.Any(o => o.CreatureId == att);
                    LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
                        can ? ImmutableArray.Create(new AttackAssignment(att, 1)) : ImmutableArray<AttackAssignment>.Empty)));
                    break;
                case OptionalEffectRequest oer when oer.ForPlayer is int fp:
                    if (!asked.Any(a => a.RequestId == oer.RequestId)) asked.Add(oer);
                    if (leaveAt is { } la && !left && la.AskedFor == fp) { left = true; eng.LeavePlayer(la.Leaver); break; }
                    LeaveForced.Ok(eng.SubmitDecision(new OptionalEffectResponse(oer.RequestId, oer.PlayerIndex, script.Count > 0 ? script.Dequeue() : true)));
                    break;
                case PriorityActionRequest pr:
                    LeaveForced.Ok(eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)));
                    break;
                default: TestHelpers.AutoHandleNonPriority(eng); break;
            }
        }
        var added = eng.Log.Skip(from).OfType<AttackerAddedEvent>().ToList();
        var loss = eng.State.Players.Select((p, i) => life[i] - p.Life).ToArray();
        int after = added.Count(a => eng.State.Objects.TryGetValue(a.AttackerId, out var o) && o.Zone == Zone.Battlefield);
        return new Run(eng, att, added, asked, loss, -loss[0], tokensAtEoc, after);
    }

    [MtgTest]
    public static void Test_B4_Myriad_Loader_VersionGate_Sentence()
    {
        var d = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Blade)).All.Single();
        Assert.True(d.Supported, "v0.28 Blade of Selves loads: " + d.UnsupportedReason);
        Assert.True(d.GrantedAbilities is { Count: 1 } g && g[0].Trigger is { Effect: CardEffect.AttackingCopies, Optional: false }, "myriad expands to its trigger");
        var old = DslLoader.LoadFromJson(Batch4DamageTests.Doc(Blade).Replace("\"" + V + "\"", "\"0.27\"")).All.Single();
        Assert.False(old.Supported, "a granted keyword ability needs a v0.28 file");
        Assert.Contains(Describe.Card(d), "Equipped creature has myriad");
    }

    /// <summary>702.116a with four players: seat 0's equipped 2/2 attacks seat 1; seats 2 and 3 are asked in turn order; each gets a
    /// tapped token copy attacking it. The copies were never declared (rulings 2015-11-04): the attack trigger fires once (1 life).
    /// 2 damage to each defender; the tokens are exiled at end of combat and cease to exist (I17).</summary>
    [MtgTest]
    public static void Test_B4_Myriad_CopiesAttackOtherOpponents_ExiledAtEndOfCombat()
    {
        var r = Play(42401, 4, 1);
        Assert.Equal(2, r.Asked.Count, "one question per opponent other than the defending player");
        Assert.True(r.Asked.Select(a => a.ForPlayer).SequenceEqual(new int?[] { 2, 3 }), "asked in turn order from the controller");
        Assert.Equal(2, r.Added.Count, "two tokens added to combat");
        Assert.True(r.Added.Select(a => a.DefenderPlayerIndex).OrderBy(x => x).SequenceEqual(new[] { 2, 3 }), "each attacks its opponent");
        foreach (var a in r.Added)
        {
            var created = r.Eng.Log.OfType<TokenCreatedEvent>().Single(t => t.Token.Id == a.AttackerId).Token;
            Assert.True(created.Tapped && created.IsToken && created.ControllerIndex == 0, "a tapped token you control");
            Assert.Equal("b4_mbear", r.Eng.Log.OfType<CopiedEvent>().Single(c => c.Entry.ObjectId == a.AttackerId).Entry.CopiedDefId, "a copy of the attacker");
        }
        Assert.Equal(2, r.Loss[1], "the original deals 2 to seat 1");
        Assert.Equal(2, r.Loss[2], "a token deals 2 to seat 2");
        Assert.Equal(2, r.Loss[3], "a token deals 2 to seat 3");
        Assert.Equal(1, r.Gain, "only the declared attacker's attack trigger (the tokens were never declared)");
        Assert.Equal(0, r.TokensAfter, "the tokens are exiled at end of combat");
        Assert.True(r.Eng.Log.OfType<DelayedTriggerCreatedEvent>().Any(), "the exile is a delayed trigger");
        Batch4DamageTests.Done(r.Eng);
    }

    /// <summary>"You may": a no for seat 2 makes no token for it; seat 3 still gets one.</summary>
    [MtgTest]
    public static void Test_B4_Myriad_DeclineOne()
    {
        var r = Play(42401, 4, 1, new[] { false, true });
        Assert.Equal(1, r.Added.Count, "one token");
        Assert.Equal(3, r.Added[0].DefenderPlayerIndex, "attacking seat 3");
        Assert.Equal(0, r.Loss[2], "seat 2 is not attacked");
        Assert.Equal(2, r.Loss[3], "seat 3 takes 2");
        Batch4DamageTests.Done(r.Eng);
    }

    /// <summary>Ruling 2015-11-04: if the defending player is your only opponent, no tokens are made (and nothing is asked).</summary>
    [MtgTest]
    public static void Test_B4_Myriad_OneOpponent_NoTokens()
    {
        var r = Play(42402, 2, 1);
        Assert.Equal(0, r.Asked.Count, "nothing to ask");
        Assert.Equal(0, r.Added.Count, "no tokens");
        Assert.Equal(2, r.Loss[1], "the original still deals its damage");
        Batch4DamageTests.Done(r.Eng);
    }

    /// <summary>Each instance of myriad triggers separately (ruling 2015-11-04): two Blades make two tokens per other opponent.</summary>
    [MtgTest]
    public static void Test_B4_Myriad_TwoInstances_TwoTokensEach()
    {
        var r = Play(42403, 3, 2);
        Assert.Equal(2, r.Asked.Count, "one question per trigger (one other opponent)");
        Assert.Equal(2, r.Added.Count, "two tokens");
        Assert.True(r.Added.All(a => a.DefenderPlayerIndex == 2), "both attack seat 2");
        Assert.Equal(4, r.Loss[2], "two tokens deal 2 each");
        Assert.Equal(0, r.TokensAfter, "all exiled");
        Batch4DamageTests.Done(r.Eng);
    }

    /// <summary>The opponent being asked about leaves (800.4a) while the question waits: the question moves on to the next opponent.</summary>
    [MtgTest]
    public static void Test_B4_Myriad_AskedOpponentLeaves_NextAsked()
    {
        var r = Play(42401, 4, 1, leaveAt: (2, 2));
        Assert.Equal(1, r.Added.Count, "one token, for seat 3");
        Assert.Equal(3, r.Added[0].DefenderPlayerIndex, "attacking seat 3");
        Assert.Equal(2, r.Loss[3], "seat 3 takes 2");
        Batch4DamageTests.Done(r.Eng);
    }

    /// <summary>The controller leaves while the question waits: the ability ends with no tokens.</summary>
    [MtgTest]
    public static void Test_B4_Myriad_ControllerLeaves_NoTokens()
    {
        var r = Play(42401, 4, 1, leaveAt: (2, 0));
        Assert.Equal(0, r.Added.Count, "no tokens");
        Batch4DamageTests.Done(r.Eng);
    }

    /// <summary>Ablation TestMyriadNotAttacking: the tokens enter untapped and never join combat (no damage to seats 2 and 3).</summary>
    [MtgTest]
    public static void Test_B4_Myriad_Ablation_NotAttacking_Fails()
    {
        GameEngine.TestMyriadNotAttacking = true;
        try
        {
            var r = Play(42401, 4, 1);
            Assert.Equal(0, r.Added.Count, "ablation: no token joins combat");
            Assert.Equal(0, r.Loss[2] + r.Loss[3], "ablation: no damage to the other opponents");
        }
        finally { GameEngine.TestMyriadNotAttacking = false; }
    }
}
