using System;
using System.Collections.Generic;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>E10 step 1: the enduring story's shortcut (CheckStory) changes no moment at which it is gained (702.195a, c; ruling 2026-06-29:
/// "at the exact moment", also when the third permanent leaves right away). Every game here is played twice, with and without the shortcut,
/// and the two logs must be the same, event for event.</summary>
public static partial class BatchE8aTests
{
    private static readonly string[] StoryCards =
    {
        Creature("st_clone", 0, 1, "\"Shapeshifter\"", ",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"copyPermanent\",\"target\":{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]}}]}"),
        Card("st_banner", "\"Enchantment\"", ",\"abilities\":[{\"kind\":\"static\",\"static\":\"grantKeyword\",\"keyword\":\"storied\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"],\"controller\":\"you\"},\"duration\":\"whileSourceRemains\"}]"),
        Card("st_tale", "\"Instant\"", ",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"grantKeyword\",\"keyword\":\"storied\",\"target\":{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"]},\"duration\":\"untilEndOfTurn\"}]}"),
        Card("st_humble", "\"Enchantment\"", ",\"abilities\":[{\"kind\":\"static\",\"static\":\"removeAllAbilities\",\"affected\":{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]},\"duration\":\"whileSourceRemains\"}]"),
    };
    /// <summary>Plays the game with the shortcut, then without it, and compares the logs.</summary>
    private static void SameMoment(Func<GameEngine> play)
    {
        var saved = _db;
        try
        {
            _db = new CardDatabase(Db().All.Concat(StoryCards.Select(c => Load(c, "0.38"))));
            foreach (var c in StoryCards.Select(c => Load(c, "0.38"))) Assert.True(c.Supported, c.Id + ": " + c.UnsupportedReason);
            string fast = Serialized(play());
            GameEngine.TestStoryNoShortcut = true;
            string full = Serialized(play());
            Assert.Equal(full, fast, "the same log, event for event");
        }
        finally { GameEngine.TestStoryNoShortcut = false; _db = saved; }
    }
    private static string Serialized(GameEngine e) => GameSerialization.LogToJson(e.Log.ToList());

    [MtgTest] public static void Test_Story_ThirdPermanentLeavesAtOnce() => SameMoment(() =>
    {
        // The second Thorin is the third permanent, and the legend rule (704.5j) takes one away at once.
        var eng = Setup(8115, new[] { "thorin_oakenshield", "e8_rock" }, Array.Empty<string>(), "thorin_oakenshield");
        Assert.False(Story(eng), "two permanents");
        int from = eng.Log.Count;
        Cast(eng, "thorin_oakenshield");
        var since = eng.Log.Skip(from).ToList();
        int entered = since.FindIndex(x => x is ObjectMovedZoneEvent { NewObject.Zone: Zone.Battlefield });
        int story = since.FindIndex(x => x is EnduringStoryEvent), left = since.FindIndex(x => x is ObjectMovedZoneEvent { FromZone: Zone.Battlefield });
        Assert.True(entered >= 0 && story > entered && left > story, $"entered {entered}, story {story}, left {left}");
        Assert.True(Story(eng) && Stories(eng) == 1, "kept, once"); Finish(eng);
        return eng;
    });
    [MtgTest] public static void Test_Story_FromACopyOfTheOpponentsStoried() => SameMoment(() =>
    {
        // My only storied permanent is a copy (707.2); it is also my third permanent that counts.
        var eng = Setup(8131, new[] { "e8_rock", "e8_rock" }, new[] { "thorin_oakenshield" }, "st_clone");
        TestHelpers.DrawUntilHas(eng, 0, "st_clone"); Settle(eng); TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "st_clone"), One(eng, "thorin_oakenshield", 1)); Settle(eng);
        Assert.True(Story(eng), "the copy has storied"); Assert.False(Story(eng, 1), "one permanent is not three"); Finish(eng);
        return eng;
    });
    [MtgTest] public static void Test_Story_FromATokenCopy() => SameMoment(() =>
    {
        var eng = Setup(8132, new[] { "e8_rock", "e8_rock" }, new[] { "thorin_oakenshield" }, "e8_twin");
        TestHelpers.DrawUntilHas(eng, 0, "e8_twin"); Settle(eng); TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "e8_twin"), One(eng, "thorin_oakenshield", 1)); Settle(eng);
        Assert.True(Story(eng), "the token copy has storied"); Assert.True(eng.State.Objects[One(eng, "thorin_oakenshield")].IsToken, "a token"); Finish(eng);
        return eng;
    });
    [MtgTest] public static void Test_Story_FromAGrantedKeyword() => SameMoment(() =>
    {
        // Nothing on the battlefield prints storied. A static gives it (layer 6) ...
        var eng = Setup(8133, new[] { "e8_bear", "e8_rock", "e8_rock", "e8_relic" }, Array.Empty<string>(), "st_banner");
        Assert.False(Story(eng), "nobody storied"); Cast(eng, "st_banner"); Assert.True(Story(eng), "a static gives it"); Finish(eng);
        return eng;
    });
    [MtgTest] public static void Test_Story_FromASpellsKeyword() => SameMoment(() =>
    {
        // ... or a spell, until end of turn.
        var eng = Setup(8144, new[] { "e8_bear", "e8_rock", "e8_rock", "e8_relic" }, Array.Empty<string>(), "st_tale");
        TestHelpers.DrawUntilHas(eng, 0, "st_tale"); Settle(eng); TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, "st_tale"), One(eng, "e8_bear")); Settle(eng);
        Assert.True(Story(eng), "a spell gives it"); Finish(eng);
        return eng;
    });
    [MtgTest] public static void Test_Story_NotWhileItLosesAllAbilities() => SameMoment(() =>
    {
        var eng = Setup(8135, new[] { "st_humble", "thorin_oakenshield", "e8_rock" }, Array.Empty<string>(), "e8_rock");
        Cast(eng, "e8_rock"); Assert.False(Story(eng), "Thorin has lost storied (613.1f)");
        eng.TestMoveObject(One(eng, "st_humble"), Zone.Graveyard); Settle(eng);
        Assert.True(Story(eng), "he has it back, and there are three"); Finish(eng);
        return eng;
    });
}
