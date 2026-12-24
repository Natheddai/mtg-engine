using System;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>0.3.31 (ruling 767b7d2, Second Opinion finding 1): a delayed trigger carries no "you may" and no search (DelayedTrigger has
/// neither, FireDueDelayed passes neither: the question was never asked and the search did nothing, with no message). Both are named
/// Unimplemented rejections now, like delayed createToken/attach/sacrifice/pump/rollDice. Carrying them through is an open item.</summary>
public static class DelayedLimitTests
{
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}";
    private static string Delayed(string effect)
        => "{\"id\":\"t\",\"oracleId\":\"t\",\"name\":\"t\",\"manaCost\":\"{1}\",\"types\":[\"Creature\"],\"subtypes\":[\"Imp\"],\"power\":1,\"toughness\":1,"
           + "\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":{\"self\":true}},\"delayUntil\":\"upkeep\",\"effects\":[" + effect + "]}]}";
    internal static readonly string OptionalDraw = Delayed("{\"node\":\"draw\",\"count\":1,\"target\":" + You + ",\"optional\":true}");
    internal static readonly string Search = Delayed("{\"node\":\"search\",\"filter\":{\"of\":\"card\"},\"destination\":\"hand\",\"shuffle\":\"after\"}");

    private static CardDefinition Load(string card) => CostModifierTests.Load(card, "0.24");

    [MtgTest]
    public static void Test_Delayed_OptionalAndSearch_NamedRejections()
    {
        CostModifierTests.Rejected(OptionalDraw, RejectionCauses.Unimplemented, "delayed trigger optional", "0.24");
        CostModifierTests.Rejected(Search, RejectionCauses.Unimplemented, "delayed trigger search", "0.24");
        // The same effects without the delay still load (only the delayed form is refused).
        Assert.True(Load(OptionalDraw.Replace(",\"delayUntil\":\"upkeep\"", "")).Supported, "optional draw, not delayed");
        Assert.True(Load(Search.Replace(",\"delayUntil\":\"upkeep\"", "")).Supported, "search, not delayed");
        Assert.True(Load(OptionalDraw.Replace(",\"optional\":true", "")).Supported, "delayed draw, not optional");
        // The manifest table is what the loader refuses (I12): each listed effect, delayed, is rejected by name; the oracle agrees.
        var bodies = new System.Collections.Generic.Dictionary<string, string>
        {
            ["addMana"] = "{\"node\":\"addMana\",\"color\":\"R\",\"target\":" + You + "}",
            ["attach"] = "{\"node\":\"attach\",\"attachment\":{\"of\":\"permanent\",\"mode\":\"target\",\"controller\":\"you\"},\"to\":{\"self\":true}}",
            ["createToken"] = "{\"node\":\"createToken\",\"name\":\"Bird\",\"types\":[\"Creature\"],\"subtypes\":[\"Bird\"],\"power\":1,\"toughness\":1,\"target\":" + You + "}",
            ["pump"] = "{\"node\":\"pump\",\"power\":1,\"toughness\":1,\"target\":{\"self\":true}}",
            ["rollDice"] = "{\"node\":\"rollDice\",\"sides\":6,\"target\":" + You + "}",
            ["sacrifice"] = "{\"node\":\"sacrifice\",\"target\":{\"self\":true}}",
            ["search"] = "{\"node\":\"search\",\"filter\":{\"of\":\"card\"},\"destination\":\"hand\",\"shuffle\":\"after\"}",
        };
        Assert.True(bodies.Keys.OrderBy(k => k).SequenceEqual(DslVocabulary.DelayedEffectsNotImplemented), "the table and this list agree");
        foreach (var (node, body) in bodies)
        {
            var d = Load(Delayed(body));
            CostModifierTests.OracleAgrees(Delayed(body), "0.24", d);
            Assert.False(d.Supported, "delayed " + node + " is refused");
            Assert.Contains(d.UnsupportedReason ?? "", "delayed trigger " + node + " not implemented");
        }
    }

    /// <summary>Ablation: without the rejection the cards load as before, and the flag is silently dropped (the old bug).</summary>
    [MtgTest]
    public static void Test_Delayed_Ablation_AcceptsAndDrops()
    {
        foreach (var (abl, card, what) in new[] { (DslLoader.DelayedAblation.AcceptOptional, OptionalDraw, "AcceptOptional"), (DslLoader.DelayedAblation.AcceptSearch, Search, "AcceptSearch") })
        {
            DslLoader.TestDelayedAblation = abl;
            try
            {
                var d = Load(card);
                Assert.True(d.Supported, "ablation " + what + ": the card loads again");
                Console.WriteLine($"  ablation {what}: loads (supported={d.Supported}); the named rejection is gone");
            }
            finally { DslLoader.TestDelayedAblation = DslLoader.DelayedAblation.None; }
        }
    }
}
