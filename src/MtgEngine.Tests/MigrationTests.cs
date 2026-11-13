using System;
using System.Collections.Generic;
using System.Linq;
// 0.2.9 pump→modifyPT loader migration (diff §1a #1, "rename-with-compat"):
// the v0.1 "pump" file spelling is validated under legacy rules (defaults
// +1/+1, symmetric only) and normalized to a modifyPT StaticDef. cards.json
// stays v0.1 (anthem_bearer keeps the pump spelling) as the compat proof —
// no card rewrite.
namespace MtgEngine.Tests;

public static class MigrationTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.1\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string PumpCard(string id, string extraPt)
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id
            + "\",\"manaCost\":\"{2}{W}\",\"types\":[\"Creature\"],\"subtypes\":[\"Soldier\"],"
            + "\"power\":2,\"toughness\":2,\"abilities\":[{\"kind\":\"static\",\"static\":\"pump\","
            + "\"target\":\"otherCreaturesYouControl\"" + extraPt + ",\"duration\":\"indefinite\"}]}";

    [MtgTest]
    public static void Test_Migration_PumpNormalizesToModifyPT()
    {
        // Explicit deltas: the pump spelling loads Supported and normalizes.
        var d = DslLoader.LoadFromJson(Doc(PumpCard("t_pa", ",\"power\":1,\"toughness\":1"))).Get("t_pa");
        Assert.True(d.Supported, d.UnsupportedReason ?? "");
        Assert.Equal(1, d.Statics!.Count);
        Assert.Equal("modifyPT", d.Statics[0].Node);
        Assert.Equal(1, d.Statics[0].Power);
        Assert.Equal(1, d.Statics[0].Toughness);
        // Omitted deltas: the legacy +1/+1 defaults still fill.
        var dd = DslLoader.LoadFromJson(Doc(PumpCard("t_pb", ""))).Get("t_pb");
        Assert.True(dd.Supported, dd.UnsupportedReason ?? "");
        Assert.Equal("modifyPT", dd.Statics![0].Node);
        Assert.Equal(1, dd.Statics[0].Power);
        Assert.Equal(1, dd.Statics[0].Toughness);
        // The legacy display string is gone: Statics carry the dispatch name.
        Assert.True(d.StaticAbilities!.Count == 1 && d.StaticAbilities[0] == "modifyPT",
            "Statics strings must carry modifyPT, got: " + string.Join(",", d.StaticAbilities ?? new List<string>()));
    }

    [MtgTest]
    public static void Test_Migration_PumpAsymmetricStillRejected()
    {
        // The symmetric-only rule rides along with the alias (asymmetric is modifyPT).
        var d = DslLoader.LoadFromJson(Doc(PumpCard("x_asym", ",\"power\":2,\"toughness\":1"))).Get("x_asym");
        Assert.False(d.Supported);
        Assert.Contains(d.UnsupportedReason ?? "", "symmetric");
    }

    [MtgTest]
    public static void Test_Migration_CardsJsonReloadIdentical()
    {
        // All 40 v0.1 cards load Supported (compat proof: cards.json keeps the
        // pump spelling for anthem_bearer — no card rewrite), and the migrated
        // shape is pinned: anthem_bearer normalizes to a modifyPT static.
        var db = TestHelpers.Cards();
        Assert.Equal(40, db.Count);
        var bad = db.All.Where(x => !x.Supported).ToList();
        Assert.Equal(0, bad.Count, "unsupported: " + string.Join(",", bad.Select(x => x.Id + ":" + x.UnsupportedReason)));
        var ab = db.Get("anthem_bearer");
        Assert.True(ab.Supported, ab.UnsupportedReason ?? "");
        Assert.NotNull(ab.Statics);
        Assert.Equal(1, ab.Statics!.Count);
        var s = ab.Statics[0];
        Assert.Equal("modifyPT", s.Node);
        Assert.Equal(1, s.Power);
        Assert.Equal(1, s.Toughness);
        Assert.Equal("otherCreaturesYouControl", s.Target);
        Assert.Equal("indefinite", s.Duration);
        Assert.True(ab.StaticAbilities!.Count == 1 && ab.StaticAbilities[0] == "modifyPT",
            "anthem_bearer Statics strings must carry the dispatch name");
        // No normalized def anywhere retains the old spelling.
        foreach (var def in db.All)
        {
            foreach (var st in def.Statics ?? Enumerable.Empty<StaticDef>())
                Assert.NotEqual("pump", st.Node, def.Id + " must normalize pump to modifyPT");
            foreach (var name in def.StaticAbilities ?? Enumerable.Empty<string>())
                Assert.True(name != "pump" && name != "anthem", def.Id + " carries a legacy statics string: " + name);
        }
    }
}
