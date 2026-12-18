using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.38 card batch 3, faces and transform (ruling ENGINE-2026-12-12-72e517c-batch3 rule 9, walkthrough 2026-12-12-batch3 §4,
/// D73): `layout: "dfc"` with `faces: [front, back]` registers two definitions linked both ways; `transform` turns the same
/// object over (701.27a/c) through TransformedEvent, only if it has not transformed since the ability was put on the stack
/// (701.27g); a new object starts front up (712.8, 400.7); a back face's mana value is the front's (712.8e); the face that is
/// up is public. Every scenario ends with ValidateState and replay-from-log equality.</summary>
public static class B3FacesTests
{
    private const string Four = "[\"double_strike\",\"first_strike\",\"haste\",\"vigilance\"]";
    private static readonly string TransformOnTwo = "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"controller\":\"you\",\"of\":\"permanent\","
        + "\"types\":[\"Creature\"],\"anyKeywords\":" + Four + "},\"atLeast\":2},\"effects\":[{\"node\":\"transform\",\"target\":{\"self\":true}}]}";
    private static readonly string Scorch = "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"damage\",\"amount\":1,"
        + "\"target\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"notKeywords\":" + Four + "}}]}";
    private static string Dfc(string id, string front, string back)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "-o\",\"name\":\"" + id + "\",\"layout\":\"dfc\",\"faces\":[" + front + "," + back + "]}";

    /// <summary>Path of Mettle // Metzali, Tower of Triumph (costs trimmed: Metzali's random destroy costs {T} here).</summary>
    internal static readonly string Path = Dfc("b3_path",
        "{\"name\":\"Path of Mettle\",\"manaCost\":\"{R}{W}\",\"types\":[\"Enchantment\"],\"supertypes\":[\"Legendary\"],\"abilities\":[" + Scorch + "," + TransformOnTwo + "]}",
        "{\"name\":\"Metzali, Tower of Triumph\",\"types\":[\"Land\"],\"supertypes\":[\"Legendary\"],\"abilities\":["
        + BCards.Act(BCards.Tap, "{\"node\":\"destroy\",\"target\":{\"mode\":\"random\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"attackedThisTurn\":true}}") + "]}");
    /// <summary>Two transform triggers from one attack (701.27g), with a 3/3 creature back face.</summary>
    internal static readonly string Twin = Dfc("b3_twin",
        "{\"name\":\"Twin Front\",\"manaCost\":\"{R}{W}\",\"types\":[\"Enchantment\"],\"abilities\":[" + TransformOnTwo + "," + TransformOnTwo + "]}",
        "{\"name\":\"Twin Back\",\"types\":[\"Creature\"],\"subtypes\":[\"Human\"],\"power\":3,\"toughness\":3,\"abilities\":[]}");
    internal static readonly string[] All = { Path, Twin };

    private static CardDatabase? _db;
    /// <summary>0.3.38 (found by the player-surface run: `CardFacts` crashed on "unless you have two or more opponents"): every batch 3
    /// test card, both faces included, has a description; the opponents condition reads as a sentence.</summary>
    [MtgTest]
    public static void Test_B3_Describe_EveryBatch3Card()
    {
        int n = 0;
        foreach (var d in Db().All.Where(d => d.Id.StartsWith("b3_"))) { Assert.True(Describe.Card(d, Db()).Length > 0, d.Id); n++; }
        Assert.True(n >= 15, $"setup: batch 3 cards described, {n}");
        Assert.Contains(Describe.Card(Db().Get("b3_seating"), Db()), "you have two or more opponents", "the opponents condition");
    }

    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase Build()
    {
        var merged = B3PathOfMettleTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in DslLoader.LoadFromJson(B3ManaTests.Doc(All)).All)
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); merged[d.Id] = d; }
        return new CardDatabase(merged.Values);
    }
    private static GameEngine Game(ulong seed, (int P, string[] Perms)[] boards, params string[] p0)
        => CostModifierTests.SetupWith(Db(), "plains", 2, seed, boards, Array.Empty<(int, string)>(), p0);
    private static int One(GameEngine eng, string id, int p = 0)
        => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].OwnerIndex == p);
    private static void Attack(GameEngine eng, params int[] attackers)
    {
        var dar = TestHelpers.SetupAttack(eng, 0);
        LeaveForced.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0, attackers.Select(a => new AttackAssignment(a, 1)).ToImmutableArray())));
    }

    /// <summary>Registration: the deck's card is the front; the back is "b3_path::back", linked both ways.</summary>
    [MtgTest]
    public static void Test_B3_Faces_TwoDefinitionsLinked()
    {
        var front = Db().Get("b3_path");
        var back = Db().Get("b3_path::back");
        Assert.Equal("b3_path::back", front.BackFaceId, "front links its back");
        Assert.Equal("b3_path", back.FrontFaceOf, "back links its front");
        Assert.Equal("Metzali, Tower of Triumph", back.Name);
        Assert.NotNull(back.Types); Assert.NotNull(front.Types);
        Assert.True(back.Types.Contains("Land") && !front.Types.Contains("Land"), "each face has its own types");
    }

    /// <summary>Magic scenario (Path of Mettle): it enters (the bear takes 1); attacking with a first striker and the bear does not
    /// transform it; attacking with the first striker and a haste creature does: the same object, now Metzali (a land), its mana
    /// value still 2 (712.8e), the back face public on the seat view; then Metzali destroys one of the attackers at random.</summary>
    [MtgTest]
    public static void Test_B3_Faces_PathOfMettle_TransformsAfterTwoQualifyingAttackers()
    {
        var eng = Game(38201, new[] { (0, new[] { "b3_pm_fs", "b3_pm_haste", "b3_pm_bear" }) }, "b3_path");
        int fs = One(eng, "b3_pm_fs"), hs = One(eng, "b3_pm_haste"), bear = One(eng, "b3_pm_bear");
        CostModifierTests.FetchOnto(eng, 0, new[] { "b3_path" });
        TestHelpers.ResolveAll(eng);
        int path = One(eng, "b3_path");
        Assert.Equal(1, eng.State.Objects[bear].Damage, "the entry trigger dealt the bear 1");
        Attack(eng, fs, bear);
        TestHelpers.ResolveAll(eng);
        Assert.False(eng.State.Objects[path].Transformed, "one qualifying attacker: no transform");
        TestHelpers.FinishCombat(eng);
        Attack(eng, fs, hs);
        TestHelpers.ResolveAll(eng);
        var o = eng.State.Objects[path];
        Assert.True(o.Transformed && o.DefinitionId == "b3_path::back" && o.TransformCount == 1, "the same object turned over");
        Assert.True(eng.Log.OfType<TransformedEvent>().Count(t => t.ObjectId == path) == 1, "one TransformedEvent");
        Assert.True(EffectHooks.DerivedTypes(o, eng.State, eng.Cards).types.Contains("Land"), "Metzali is a land");
        Assert.Equal(2, Amounts.ManaValue(o, eng.State, eng.Cards), "the back face's mana value is the front's (712.8e)");
        Assert.True(eng.Seat(1).View().Battlefield.Single(p => p.ObjectId == path).Transformed, "the face that is up is public");
        TestHelpers.FinishCombat(eng);
        int mark = eng.Log.Count;
        ActivatedAbilityTests.Must(ActivatedAbilityTests.Act(eng, 0, path), "Metzali's ability");
        TestHelpers.ResolveAll(eng);
        var pick = eng.Log.Skip(mark).OfType<RandomChosenEvent>().Single();
        Assert.True(pick.Among.OrderBy(x => x).SequenceEqual(new[] { fs, hs }.OrderBy(x => x)), "the two attackers this turn");
        Assert.False(eng.State.Battlefield.Contains(pick.Chosen), "the chosen attacker is destroyed");
        CostModifierTests.Finish(eng);
    }

    /// <summary>701.27g: two transform triggers from one attack: the first turns it over, the second does nothing (it transformed
    /// since that ability was put on the stack). Ablation TransformIgnoresStamp: the second turns it back.</summary>
    [MtgTest]
    public static void Test_B3_Faces_SecondTransformTrigger_DoesNothing()
    {
        void Run()
        {
            var eng = Game(38202, new[] { (0, new[] { "b3_pm_fs", "b3_pm_haste" }) }, "b3_twin");
            int fs = One(eng, "b3_pm_fs"), hs = One(eng, "b3_pm_haste");
            CostModifierTests.FetchOnto(eng, 0, new[] { "b3_twin" });
            TestHelpers.ResolveAll(eng);
            int twin = One(eng, "b3_twin");
            Attack(eng, fs, hs);
            TestHelpers.ResolveAll(eng);
            Assert.Equal(2, eng.Log.OfType<TriggerPlacedEvent>().Count(e => e.DefinitionId == "b3_twin"), "two triggers");
            var o = eng.State.Objects[twin];
            Assert.True(o.Transformed && o.TransformCount == 1, "transformed once: the second trigger did nothing");
            TestHelpers.FinishCombat(eng);
            CostModifierTests.Finish(eng);
        }
        Run();
        GameEngine.TestB3AttackAblation = GameEngine.B3AttackAblation.TransformIgnoresStamp;
        try { B1ProtectionTests.Fails(Run, "ablation: 701.27g ignored"); }
        finally { GameEngine.TestB3AttackAblation = GameEngine.B3AttackAblation.None; }
    }

    /// <summary>712.8 / 400.7: the back-face creature (Twin Back, 3/3, mana value 2) goes to the graveyard and is the front there,
    /// a new object with nothing transformed.</summary>
    [MtgTest]
    public static void Test_B3_Faces_LeavingTheBattlefield_FrontUp()
    {
        var eng = Game(38203, new[] { (0, new[] { "b3_pm_fs", "b3_pm_haste" }) }, "b3_twin");
        int fs = One(eng, "b3_pm_fs"), hs = One(eng, "b3_pm_haste");
        CostModifierTests.FetchOnto(eng, 0, new[] { "b3_twin" });
        TestHelpers.ResolveAll(eng);
        int twin = One(eng, "b3_twin");
        Attack(eng, fs, hs);
        TestHelpers.ResolveAll(eng);
        TestHelpers.FinishCombat(eng);
        var back = eng.State.Objects[twin];
        Assert.Equal((3, 3), EffectHooks.LayeredPT(back, eng.State, eng.Cards), "the back face's 3/3");
        Assert.Equal(2, Amounts.ManaValue(back, eng.State, eng.Cards), "mana value from the front");
        int mark = eng.Log.Count;
        eng.TestMoveObject(twin, Zone.Graveyard);
        var moved = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == twin).NewObject;
        Assert.True(moved.DefinitionId == "b3_twin" && !moved.Transformed && moved.TransformCount == 0, "a new object, front up (712.8)");
        Assert.Equal("b3_twin::back", eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Single(m => m.OldObjectId == twin).LastKnown.DefinitionId,
            "last known information is the back face");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Version and shape gates: dfc at 0.26 refused; `faces` outside dfc refused; a back face with a manaCost, or a third
    /// face, is a Structure failure; an unsupported back face makes the card unsupported, named.</summary>
    [MtgTest]
    public static void Test_B3_Faces_Gates()
    {
        CardDefinition Load(string ver, string card) => DslLoader.LoadFromJson("{\"schemaVersion\":\"" + ver + "\",\"cards\":[" + card + "]}").All.First();
        Assert.False(Load("0.26", Twin).Supported, "dfc at 0.26");
        var odd = Load("0.27", "{\"id\":\"b3_x\",\"oracleId\":\"b3-x\",\"name\":\"X\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"faces\":[]}");
        Assert.True(!odd.Supported && odd.UnsupportedReason!.Contains("faces"), "faces outside dfc: " + odd.UnsupportedReason);
        var cost = Load("0.27", Dfc("b3_y", "{\"name\":\"Y\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"]}", "{\"name\":\"Y2\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"]}"));
        Assert.True(!cost.Supported && cost.UnsupportedCause == RejectionCauses.Structure, "a back face with a mana cost: " + cost.UnsupportedReason);
        var bad = Load("0.27", Dfc("b3_z", "{\"name\":\"Z\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"]}", "{\"name\":\"Z2\",\"types\":[\"Artifact\"],\"abilities\":[{\"kind\":\"nonsense\"}]}"));
        Assert.True(!bad.Supported && bad.UnsupportedReason!.StartsWith("back face: "), "the back face's problem is named: " + bad.UnsupportedReason);
    }
}
