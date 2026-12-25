using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Collections.Immutable;
// Card DSL v0.1: versioning, loader contract (unsupported, never crash/silent),
// capabilities manifest, and check-card smoke checks.
using System.Text.Json;

namespace MtgEngine.Tests;

public static class DslTests
{
    private static string Doc(params string[] cards)
        => "{\"schemaVersion\":\"0.1\",\"cards\":[" + string.Join(",", cards) + "]}";

    private static string Mini(string id, string kinds, string extra = "")
        => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "-test-001\",\"name\":\"" + id + "\",\"types\":[" + kinds + "]" + extra + "}";

    [MtgTest]
    public static void Test_Dsl_VersionRejected()
    {
        // Wrong major, higher minor, missing, and malformed versions all fail the file.
        // DSL 0.5 is the current vocabulary slice (0.1/0.2/0.3/0.4 stay compatible).
        foreach (var v in new[] { "1.0", "0.47", "9.9" })
        {
            var doc = "{\"schemaVersion\":\"" + v + "\",\"cards\":[]}";
            try { DslLoader.LoadFromJson(doc); Assert.Fail("version " + v + " should be rejected"); }
            catch (InvalidDataException ex) { Assert.Contains(ex.Message, "incompatible"); }
        }
        foreach (var v in new[] { "0.1", "0.2", "0.3", "0.4", "0.5" })
        {
            var doc = "{\"schemaVersion\":\"" + v + "\",\"cards\":[]}";
            DslLoader.LoadFromJson(doc); // must not throw
        }
        try { DslLoader.LoadFromJson("{\"cards\":[]}"); Assert.Fail("missing version should be rejected"); }
        catch (InvalidDataException ex) { Assert.Contains(ex.Message, "schemaVersion"); }
        try { DslLoader.LoadFromJson("{\"schemaVersion\":\"abc\",\"cards\":[]}"); Assert.Fail("malformed version should be rejected"); }
        catch (InvalidDataException ex) { Assert.Contains(ex.Message, "schemaVersion"); }
    }

    [MtgTest]
    public static void Test_Dsl_MigratedSetFullySupported()
    {
        // The whole migrated test set loads with zero unsupported cards (no behavior change).
        var db = TestHelpers.Cards();
        Assert.Equal(40, db.Count);
        var bad = db.All.Where(d => !d.Supported).ToList();
        Assert.Equal(0, bad.Count, "unsupported: " + string.Join(",", bad.Select(d => d.Id + ":" + d.UnsupportedReason)));
    }

    [MtgTest]
    public static void Test_Dsl_UnknownEffectNode_Unsupported()
    {
        // A spell with an undefined effect node loads fine but is flagged, naming the node.
        var doc = Doc(Mini("doom", "\"Sorcery\"",
            ",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"annihilate\",\"target\":\"you\"}]}"));
        var db = DslLoader.LoadFromJson(doc);
        var def = db.Get("doom");
        Assert.False(def.Supported);
        Assert.Contains(def.UnsupportedReason ?? "", "annihilate");
    }

    [MtgTest]
    public static void Test_Dsl_WiredEffectNode_Supported()
    {
        // damage was the Part-A example of "defined but not wired"; the one-shot
        // wiring batch maps it (Bolt shape) to DamageAny with a chosen target.
        var doc = Doc(Mini("bolt", "\"Sorcery\"",
            ",\"manaCost\":\"{R}\",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"damage\",\"target\":\"targetCreature\",\"amount\":3}]}"));
        var db = DslLoader.LoadFromJson(doc);
        Assert.True(db.Get("bolt").Supported, "bolt must be supported (" + db.Get("bolt").UnsupportedReason + ")");
        Assert.Equal(CardEffect.DamageAny, db.Get("bolt").Effect);
        Assert.Equal(3, db.Get("bolt").EffectValue);
        Assert.Equal(1, db.Get("bolt").TargetsRequired);
    }

    [MtgTest]
    public static void Test_Dsl_UnknownTrigger_Unsupported()
    {
        var doc = Doc(Mini("seer", "\"Creature\"",
            ",\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"planeswalk\",\"scope\":\"self\"},\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]}]"));
        var db = DslLoader.LoadFromJson(doc);
        Assert.False(db.Get("seer").Supported);
        Assert.Contains(db.Get("seer").UnsupportedReason ?? "", "planeswalk");
    }

    [MtgTest]
    public static void Test_Dsl_UnknownKeyword_Unsupported()
    {
        var doc = Doc(Mini("strange", "\"Creature\"", ",\"power\":2,\"toughness\":2,\"keywords\":[\"flying\",\"phasing\"]"));
        var db = DslLoader.LoadFromJson(doc);
        Assert.False(db.Get("strange").Supported);
        Assert.Contains(db.Get("strange").UnsupportedReason ?? "", "phasing");
    }

    [MtgTest]
    public static void Test_Dsl_ModalAndMultiface_Unsupported()
    {
        var modal = Doc(Mini("charm", "\"Instant\"",
            ",\"modes\":{\"choose\":1,\"options\":[{\"label\":\"Draw\",\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]},{\"label\":\"Life\",\"effects\":[{\"node\":\"gainLife\",\"target\":\"you\",\"amount\":2}]}]}"));
        Assert.False(DslLoader.LoadFromJson(modal).Get("charm").Supported);
        Assert.Contains(DslLoader.LoadFromJson(modal).Get("charm").UnsupportedReason ?? "", "modal");
        var split = Doc(Mini("half", "\"Sorcery\"", ",\"layout\":\"split\",\"faces\":[{\"name\":\"A\",\"types\":[\"Sorcery\"]},{\"name\":\"B\",\"types\":[\"Sorcery\"]}]"));
        Assert.False(DslLoader.LoadFromJson(split).Get("half").Supported);
        Assert.Contains(DslLoader.LoadFromJson(split).Get("half").UnsupportedReason ?? "", "split");
    }

    [MtgTest]
    public static void Test_Dsl_CastUnsupported_RejectedWithReason()
    {
        // An unsupported card sits in hand but can never be cast: rejection carries the DSL reason.
        // (The one-shot wiring batch supports Bolt now, so this uses an unknown node instead.)
        var doc = Doc(Mini("doom", "\"Sorcery\"",
            ",\"manaCost\":\"{R}\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"annihilate\",\"target\":\"you\"}]}"));
        var db = new CardDatabase(TestHelpers.Cards().All.Concat(DslLoader.LoadFromJson(doc).All));
        var eng = GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2,
            Decklists = new List<List<string>>
            {
                TestHelpers.Deck(("mountain", 20), ("doom", 3)),
                TestHelpers.Deck(("forest", 20), ("grizzly", 3)),
            },
            Seed = 77,
            Cards = db,
        });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.DrawUntilHas(eng, 0, "doom", 1);
        TestHelpers.GoToMainFor(eng, 0);
        TestHelpers.PlayLandThenTapAll(eng, 0);
        int hid = TestHelpers.HandCardOf(eng, 0, "doom");
        Assert.True(hid >= 0, "holds the unsupported spell");
        var pr = eng.Pending as PriorityActionRequest;
        Assert.NotNull(pr);
        var r = eng.SubmitDecision(new PriorityActionResponse(pr!.RequestId, 0, PriorityActionType.CastSpell, hid));
        Assert.False(r.Ok, "unsupported card must not cast");
        Assert.Contains(r.Rejection?.Reason ?? "", "not supported");
        Assert.Contains(r.Rejection?.Reason ?? "", "annihilate");
    }

    [MtgTest]
    public static void Test_Dsl_Capabilities_ListsImplementedNodes()
    {
        var json = DslCapabilities.ToJson();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal(EngineVersion.Current, root.GetProperty("engine").GetString());
        Assert.Equal(DslVersion.Supported, root.GetProperty("dsl").GetString());
        var nodes = root.GetProperty("effectNodes").EnumerateArray().Select(e => e.GetString()).ToList();
        foreach (var n in new[] { "draw", "destroy", "destroyAll", "counter", "gainLife", "addMana", "damage", "loseLife", "createToken", "addCounters", "moveZone" })
            Assert.True(nodes.Contains(n), "capabilities must list " + n);
        var notImpl = root.GetProperty("effectNodesDefinedNotImplemented").EnumerateArray().Select(e => e.GetString()).ToList();
        // Copy slice: copyPermanent + copySpell bind now; 0.3.42 (batch 4) binds preventDamage
        // one-shot (Opal-Eye's shield), so only the instead-only skip remains deferred — exactly.
        Assert.Equal("skip",
            string.Join(",", notImpl.OrderBy(n => n, StringComparer.Ordinal)));
        var targets = root.GetProperty("spellTargets").EnumerateArray().Select(e => e.GetString()).ToList();
        foreach (var t in new[] { "none", "targetCreature", "targetSpell", "targetAny", "targetPlayer", "targetOpponent" })
            Assert.True(targets.Contains(t), "capabilities must list spell target " + t);
    }

    private static string OutcomeOf(string report, string card)
    {
        using var doc = JsonDocument.Parse(report);
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            if (r.GetProperty("card").GetString() == card)
                return r.GetProperty("outcome").GetString() + "|" + r.GetProperty("reason").GetString();
        return "missing";
    }

    [MtgTest]
    public static void Test_Dsl_CheckCard_Pass()
    {
        // One representative per spell shape + a dies trigger, each as a single-card file.
        string div = "{\"schemaVersion\":\"0.1\",\"cards\":[{\"id\":\"divination\",\"oracleId\":\"div-test\",\"name\":\"Divination\",\"manaCost\":\"{2}{U}\",\"types\":[\"Sorcery\"],\"text\":\"Draw two cards.\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":2}]}}]}";
        string divOut = OutcomeOf(CheckCard.RunJson(div), "divination");
        Assert.True(divOut.StartsWith("pass"), divOut);
        string mur = "{\"schemaVersion\":\"0.1\",\"cards\":[{\"id\":\"murder\",\"oracleId\":\"mur-test\",\"name\":\"Murder\",\"text\":\"Destroy target creature.\",\"manaCost\":\"{1}{B}{B}\",\"types\":[\"Instant\"],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"destroy\",\"target\":\"targetCreature\"}]}}]}";
        string murOut = OutcomeOf(CheckCard.RunJson(mur), "murder");
        Assert.True(murOut.StartsWith("pass"), murOut);
        string can = "{\"schemaVersion\":\"0.1\",\"cards\":[{\"id\":\"cancel\",\"oracleId\":\"can-test\",\"name\":\"Cancel\",\"text\":\"Counter target spell.\",\"manaCost\":\"{1}{U}{U}\",\"types\":[\"Instant\"],\"spell\":{\"targets\":\"targetSpell\",\"effects\":[{\"node\":\"counter\",\"target\":\"targetSpell\"}]}}]}";
        string canOut = OutcomeOf(CheckCard.RunJson(can), "cancel");
        Assert.True(canOut.StartsWith("pass"), canOut);
        string imp = "{\"schemaVersion\":\"0.1\",\"cards\":[{\"id\":\"mire_imp\",\"oracleId\":\"imp-test\",\"name\":\"Mire Imp\",\"manaCost\":\"{1}{B}\",\"types\":[\"Creature\"],\"subtypes\":[\"Imp\"],\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"scope\":\"self\"},\"effects\":[{\"node\":\"draw\",\"target\":\"you\",\"count\":1}]}]}]}";
        string impOut = OutcomeOf(CheckCard.RunJson(imp), "mire_imp");
        Assert.True(impOut.StartsWith("pass"), impOut);
    }

    [MtgTest]
    public static void Test_Dsl_CheckCard_Unsupported()
    {
        // Unknown nodes still report unsupported (Bolt is supported since the one-shot wiring batch).
        string doom = "{\"schemaVersion\":\"0.1\",\"cards\":[{\"id\":\"doom\",\"oracleId\":\"doom-test\",\"name\":\"Doom\",\"manaCost\":\"{R}\",\"types\":[\"Sorcery\"],\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"annihilate\",\"target\":\"you\"}]}}]}";
        string o = OutcomeOf(CheckCard.RunJson(doom), "doom");
        Assert.True(o.StartsWith("unsupported"), o);
        Assert.Contains(o, "annihilate");
    }
}
