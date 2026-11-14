// Slice A2 (ruling 7cf8241): `Selectors` unit tests. The reference functions below are the pre-A2 engine code, copied
// verbatim in meaning (`TeamMatches` and the `LayerOpKey` reads of 0.2.19/A1), so each table cell compares new vs old.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace MtgEngine.Tests;

public static class A2SelectorTests
{
    // Pre-A2 TeamMatches (Effects.cs at 7cf8241).
    private static bool OldTeamMatches(string target, int objId, int controller, List<string> types, int srcId, int srcController)
    {
        bool isCreature = types.Contains("Creature");
        return target switch
        {
            "otherCreaturesYouControl" => isCreature && controller == srcController && objId != srcId,
            "creaturesYouControl" => isCreature && controller == srcController,
            "eachCreature" => isCreature,
            _ => false,
        };
    }

    [MtgTest]
    public static void Test_A2_StaticSelectors_MatchExactlyLikeTeamMatches()
    {
        var words = new[] { "otherCreaturesYouControl", "creaturesYouControl", "eachCreature", "noSuchWord" };
        var typeSets = new[] { new List<string> { "Creature" }, new List<string> { "Land" }, new List<string>(), new List<string> { "Creature", "Land" } };
        int cells = 0;
        foreach (var w in words)
            foreach (var ty in typeSets)
                foreach (int ctl in new[] { 0, 1, 2 })
                    foreach (int obj in new[] { 10, 11 })
                    {
                        bool old = OldTeamMatches(w, obj, ctl, ty, srcId: 10, srcController: 0);
                        var sel = Selectors.Shorthand("staticAffected", w);
                        bool now = sel != null && Selectors.Matches(sel, new Candidate(CandidateKind.Permanent, obj, new CharView(ctl, ty)), new SelectorContext(10, 0));
                        Assert.Equal(old, now, $"{w} types=[{string.Join(",", ty)}] ctl={ctl} obj={obj}");
                        cells++;
                    }
        Assert.Equal(96, cells);
    }

    [MtgTest]
    public static void Test_A2_LayerOpKey_ReadsFromSelectorFields()
    {
        // Pre-A2 builder: ReadsController = target != "eachCreature"; ReadsTypes = TeamNeedsCreature(target) = true.
        foreach (var w in new[] { "otherCreaturesYouControl", "creaturesYouControl", "eachCreature" })
        {
            var (c, t) = Selectors.Reads(Selectors.Shorthand("staticAffected", w));
            Assert.Equal(w != "eachCreature", c, "ReadsController " + w);
            Assert.True(t, "ReadsTypes " + w);
        }
        // §12 finding 5: a host relation reads neither (the old builder said types=true for every entry).
        using (var d = JsonDocument.Parse("{\"of\":\"permanent\",\"relation\":\"host\",\"mode\":\"each\"}"))
            Assert.Equal((false, false), Selectors.Reads(Selectors.Parse(d.RootElement)));
        using (var d = JsonDocument.Parse("{\"of\":\"permanent\",\"controller\":\"any\",\"subtypes\":[\"Elf\"]}"))
            Assert.Equal((false, true), Selectors.Reads(Selectors.Parse(d.RootElement)));
        // Why the reads matter (613.8): a controller-writing op at a later timestamp goes first only for ops that read the
        // controller. eachCreature (reads none) keeps timestamp order; creaturesYouControl is reordered.
        var writer = new EffectHooks.LayerOpKey(0, 20, false, true, true, false);
        var each = new EffectHooks.LayerOpKey(1, 10, false, true, false, false);
        var mine = new EffectHooks.LayerOpKey(1, 10, true, true, false, false);
        Assert.Equal("1,0", string.Join(",", EffectHooks.DependencyOrder(new[] { writer, each })));
        Assert.Equal("0,1", string.Join(",", EffectHooks.DependencyOrder(new[] { writer, mine })));
    }

    [MtgTest]
    public static void Test_A2_TargetSelectors_Semantics()
    {
        var ctx = new SelectorContext(-1, 0);
        Candidate Perm(params string[] t) => new(CandidateKind.Permanent, 5, new CharView(1, t));
        Candidate Player(int p) => new(CandidateKind.Player, p, new CharView(p, Array.Empty<string>()));
        Candidate Spell() => new(CandidateKind.Spell, 7, new CharView(1, new[] { "Instant" }));
        bool M(string w, Candidate c) => Selectors.Matches(Selectors.Shorthand("target", w)!, c, ctx);
        Assert.True(M("targetCreature", Perm("Creature")));
        Assert.False(M("targetCreature", Perm("Land")));
        Assert.False(M("targetCreature", Player(1)));
        // CR 115.4: any target = creature, player, planeswalker, battle; never a land or a spell.
        Assert.True(M("targetAny", Perm("Creature")));
        Assert.True(M("targetAny", Player(0)));
        Assert.False(M("targetAny", Perm("Land")));
        Assert.False(M("targetAny", Spell()));
        Assert.True(M("targetPlayer", Player(0)));
        Assert.False(M("targetPlayer", Perm("Creature")));
        Assert.True(M("targetOpponent", Player(1)));
        Assert.False(M("targetOpponent", Player(0)), "the caster is not an opponent");
        Assert.True(M("targetSpell", Spell()));
        Assert.False(M("targetSpell", Perm("Creature")));
        // Fields without behaviour in A2 refuse loudly instead of matching silently.
        using var d = JsonDocument.Parse("{\"of\":\"permanent\",\"stats\":[{\"stat\":\"power\",\"op\":\">=\",\"n\":2}]}");
        var sel = Selectors.Parse(d.RootElement);
        bool threw = false;
        try { Selectors.Matches(sel, Perm("Creature"), ctx); } catch (InvalidOperationException) { threw = true; }
        Assert.True(threw, "an unhandled selector field must throw, not match");
    }
}
