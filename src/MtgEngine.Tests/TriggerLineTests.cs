// PlayerApi 1.37.0 (D121; 603.2): a triggered ability is a sentence that says what set it off, on the stack, in its target prompt, in its "you may" and when it is dropped.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.WardTests;
namespace MtgEngine.Tests;

public static class TriggerLineTests
{
    /// <summary>The four decks' cards and every shape file's, with the made-up cards of the protection tests.</summary>
    internal static CardDatabase Db() => _db ??= Build();
    private static CardDatabase? _db;
    private static CardDatabase Build()
    {
        var all = CardTextCoverageTests.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in B1ProtectionTests.Db().All) all.TryAdd(d.Id, d);
        foreach (var f in Directory.GetFiles(Path.Combine(HardeningTests.FindRepoRoot()!, "src", "MtgEngine.Tests", "data", "shapes"), "*.json").OrderBy(f => f, StringComparer.Ordinal))
            foreach (var d in DslLoader.LoadFromJson(File.ReadAllText(f)).All) if (d.Supported) all[d.Id] = d;
        return new CardDatabase(all.Values);
    }

    /// <summary>Words of the log that no player should read.</summary>
    internal static string? Internal(string? text)
        => text == null ? "nothing" : new[] { "(watcher", " ETB", " reflexive", " delayed", Describe.Marker }.FirstOrDefault(w => text.Contains(w, StringComparison.Ordinal));

    private static string Line(GameEngine eng, int seat = 0) => eng.ViewFor(seat).Stack[^1].Description!;
    private static void ToStack(GameEngine eng) => LeaveForced.Until(eng, e => e.Pending is PriorityActionRequest && e.State.Stack.Any(s => s.Kind == StackItemKind.TriggeredAbility));

    /// <summary>Tarrian's Soulcleaver: the line names what died, to everyone, also after the Equipment has left (113.7a).</summary>
    [MtgTest] public static void Test_TriggerLine_Soulcleaver_NamesWhatDied()
    {
        var eng = BoardOn(Db(), 11, new[] { 0, 0 }, new[] { (0, "tarrian_s_soulcleaver"), (0, "grizzly"), (1, "giant_spider") }, Array.Empty<string>());
        int spider = One(eng, "giant_spider", 1), blade = One(eng, "tarrian_s_soulcleaver", 0);
        eng.TestMoveObject(spider, Zone.Graveyard); ToStack(eng);
        string name = eng.Cards.Get("giant_spider").Name;
        string want = $"{name} died. Whenever another artifact or creature is put into a graveyard from the battlefield, put a +1/+1 counter on equipped creature.";
        Assert.Equal(want, Line(eng)); Assert.Equal(want, Line(eng, 1), "public");
        Assert.True(eng.State.Stack[^1].TriggerName!.Contains("(watcher", StringComparison.Ordinal), "the log keeps its own name");
        GameEngine.TestInternalTriggerNames = true;
        try { Assert.Equal("(watcher", Internal(Line(eng)), "ablation: the internal name comes back"); } finally { GameEngine.TestInternalTriggerNames = false; }
        eng.TestMoveObject(blade, Zone.Graveyard);
        Assert.Equal(want, eng.ViewFor(1).Stack.First(s => s.SourceObjectId == null).Description, "its source has left the battlefield");
        CostModifierTests.Finish(eng);
    }

    /// <summary>Every triggered ability of every deck and shape card has a sentence with no internal word in it.</summary>
    [MtgTest] public static void Test_TriggerLine_EveryCard_HasASentence()
    {
        var bad = new List<string>(); int n = 0;
        foreach (var d in Db().All.Where(d => d.Supported))
            foreach (var t in (d.Triggers ?? new()).Concat((d.GrantedAbilities ?? new()).Where(g => g.Trigger != null).Select(g => g.Trigger!)))
            {
                n++;
                string text = Describe.TriggerText(d, t, Db());
                if ((Internal(text) ?? CardTextCoverageTests.Gap(text)) is { } why && !(why == "underscore" && d.Name.Contains('_'))) bad.Add($"{d.Id}: {why}: {text}");
            }
        Assert.True(n > 150, $"setup: {n} abilities"); Assert.Equal("", string.Join("\n", bad));
    }
}
