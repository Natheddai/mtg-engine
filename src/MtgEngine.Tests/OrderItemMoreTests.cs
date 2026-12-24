using System; using System.Collections.Generic; using System.Collections.Immutable; using System.Linq; using MtgEngine; using static MtgEngine.Tests.WardTests;
namespace MtgEngine.Tests;
public static class OrderItemMoreTests
{
    private static CardDatabase With(params string[] files)
    {
        var all = Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        void Add(string json) { foreach (var d in DslLoader.LoadFromJson(json).All) { Assert.True(d.Supported, d.Id + ": " + d.UnsupportedReason); all[d.Id] = d; } }
        foreach (var f in files) Add(AuraTests.Shape(f));
        string Samurai(string id) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{W}\",\"colorIdentity\":[\"W\"],\"types\":[\"Creature\"],\"subtypes\":[\"Samurai\"],\"power\":2,\"toughness\":2}";
        Add("{\"schemaVersion\":\"0.44\",\"cards\":[" + Samurai("m_boss") + "," + Samurai("m_sam") + "]}"); return new CardDatabase(all.Values);
    }

    /// <summary>The scry of Path of Ancestry (D97) was set off by casting the spell, not by a target. FAILS on 0.3.68: "When you do, scry 1." and "Path of Ancestry became the target of m_sam".</summary>
    [MtgTest] public static void Test_OrderItems_ManaThatTriggersWhenSpent()
    {
        var db = With("convoke-path-of-ancestry"); string path = DslLoader.LoadFromJson(AuraTests.Shape("convoke-path-of-ancestry")).All.First().Id;
        var eng = BoardOn(db, 5, new[] { 0, 0 }, new[] { (0, path) }, new[] { "m_sam" }, new List<List<string>> { new() { "m_boss" }, new() });
        int p = One(eng, path, 0), h = Put(eng, 0, "m_sam", Zone.Hand); eng.TestFact(new ObjectTappedEvent(0, p, false)); PassTo(eng, 0);
        Ok(ModesTests.Start(eng, 0, p, 0)); if (eng.Pending is ManaChoiceRequest mc) Ok(eng.SubmitDecision(new ManaChoiceResponse(mc.RequestId, 0, 0)));
        ModesTests.Say(eng, ModesTests.Start(eng, 0, h, -1), null, null);
        var item = eng.TriggerItem(0, eng.Log.OfType<TriggerQueuedEvent>().Last().Trigger); Console.WriteLine($"  {item.SourceName} | {item.Text} | {item.Cause}");
        Assert.True(!item.Cause!.Contains("target", StringComparison.Ordinal) && item.Cause.Contains("cast m_sam", StringComparison.Ordinal), "what set it off: " + item.Cause);
        Assert.True(!item.Text.StartsWith("When you do", StringComparison.Ordinal) && item.Text.Contains("mana is spent", StringComparison.Ordinal), "its text: " + item.Text);
    }

    /// <summary>Duergar Hedge-Mage's two abilities always trigger together. FAILS on 0.3.68: both items show the whole card with "(an ability this text doesn't describe yet)", word for word the same.</summary>
    [MtgTest] public static void Test_OrderItems_HedgeMage_TwoDifferentTexts()
    {
        var db = With("b6a-hedge-mage"); var d = DslLoader.LoadFromJson(AuraTests.Shape("b6a-hedge-mage")).All.First();
        var eng = BoardOn(db, 5, new[] { 0, 0 }, new[] { (0, "plateau"), (0, "plateau"), (1, "m_sam") }, new[] { d.Id });
        eng.TestMoveObject(Put(eng, 0, d.Id, Zone.Hand), Zone.Battlefield); LeaveForced.Until(eng, e => e.Pending is TriggerOrderRequest || e.Pending is PriorityActionRequest);
        var q = (TriggerOrderRequest)eng.Pending!; Console.WriteLine("  " + string.Join(" // ", q.Items!.Value.Select(i => i.Text.Replace("\n", " / "))));
        Assert.Equal(2, q.Items!.Value.Select(i => (i.SourceName, i.Text, i.Cause)).Distinct().Count(), "two items a player can tell apart");
        Assert.True(q.Items.Value.All(i => !i.Text.Contains(Describe.Marker, StringComparison.Ordinal)), "each says its own text");
    }
}

