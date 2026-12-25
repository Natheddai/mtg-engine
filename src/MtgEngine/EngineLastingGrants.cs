// "That creature gains bushido 1 and becomes a Samurai in addition to its other creature types", with no end (0.3.72, schema v0.46, DECISIONS D106; ruling
// ENGINE-2026-12-24-small-shapes, slice B): Sensei Golden-Tail.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>One activated ability, judged and lowered whole (manifest `abilityShapes`): N [name] counters on target creature; it gains bushido N (702.45a) and becomes the listed creature types too
/// (205.1b), both with no end (611.2a). The counter is only a marker: it holds neither (Wizards 2004-12-01). Each use makes entries of its own, so bushido comes once more each time, and each
/// triggers by itself (702.45b).</summary>
internal static class LastingGrants
{
    internal const string Since = DslVocabulary.Batch14Since, ShapeName = "markGrantBecome", TypesToken = "$creatureTypes";
    private const string Target = "\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}", NoEnd = "\"duration\":\"indefinite\"";
    internal static AbilityShapes.Shape Shape => new(ShapeName, "activated", Since, JsonDocument.Parse("[{\"node\":\"addCounters\",\"kind\":\"$namedCounter\",\"count\":\"$n\"," + Target
        + "},{\"node\":\"grantAbility\",\"ability\":{\"kind\":\"keyword\",\"keyword\":\"bushido\",\"n\":\"$n\"}," + NoEnd + "," + Target
        + "},{\"node\":\"changeTypes\",\"addSubtypes\":\"" + TypesToken + "\"," + NoEnd + "," + Target + "}]").RootElement.Clone()) { SharesTarget = true };

    /// <summary>The ability has one target; each of its effects is about that creature.</summary>
    internal static ImmutableArray<AbilityEffect> Lower(JsonElement ef) => ImmutableArray.Create(
        new AbilityEffect(CardEffect.AddCounters, ef[0].GetProperty("count").GetInt32(), 1, "creature", null, ef[0].GetProperty("kind").GetString(), "targetCreature"),
        new AbilityEffect(CardEffect.GrantAbility, 0, 1, "creature", null, null, "targetCreature", Power: ef[1].GetProperty("ability").GetProperty("n").GetInt32(), Duration: "indefinite"),
        new AbilityEffect(CardEffect.ChangeTypes, 0, 1, "creature", null, null, "targetCreature", Duration: "indefinite")
            { AddSubtypes = ef[2].GetProperty("addSubtypes").EnumerateArray().Select(t => SubtypeTable.Normalize(t.GetString()!)).ToImmutableArray() });

    /// <summary>Puts the ability it gives beside those the card's statics give (CardDefinition.GrantedAbilities), where the entry on the creature finds it (EffectHooks.GrantedAbilitiesOf).</summary>
    internal static ActivatedDef Register(ActivatedDef ability, string cardId, ref List<GrantedAbility>? granted)
    {
        int i = ability.Effects.ToList().FindIndex(e => e.Effect == CardEffect.GrantAbility);
        if (i < 0) return ability;
        (granted ??= new List<GrantedAbility>()).Add(new GrantedAbility(null, Bushido(ability.Effects[i].Power)));
        var list = ability.Effects.ToList();
        list[i] = list[i] with { GrantIndex = granted.Count - 1, GrantFrom = cardId };
        return ability with { Effects = list };
    }

    private static readonly ConcurrentDictionary<int, TriggerDef> Triggers = new();
    /// <summary>The trigger that a card with bushido N has, from the loader's own expansion of the keyword.</summary>
    private static TriggerDef Bushido(int n) => Triggers.GetOrAdd(n, k => DslLoader.LoadFromJson("{\"schemaVersion\":\"" + Since + "\",\"cards\":[{\"id\":\"bushido\",\"oracleId\":\"bushido\",\"name\":\"Bushido\",\"types\":[\"Creature\"],"
        + "\"subtypes\":[],\"power\":1,\"toughness\":1,\"text\":\"\",\"abilities\":[{\"kind\":\"keyword\",\"keyword\":\"bushido\",\"n\":" + k + "}]}]}").Get("bushido").Triggers![0]);
}
