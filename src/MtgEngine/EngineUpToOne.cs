// "Up to one target ..." in an ability or a spell, and exile until its owner's next end step (0.3.74, schema v0.46, DECISIONS D108; ruling ENGINE-2026-12-24-planeswalkers,
// slice 2): The Wandering Emperor, The Eternal Wanderer, Banishing Slash.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>Four listed shapes (manifest `abilityShapes`), each judged and lowered whole. All the effects of an ability with one target are about that target (Shape.SharesTarget). With no target
/// chosen (115.6) nothing about it happens and the rest does; with a target that has become illegal nothing happens at all (608.2b).</summary>
internal static class UpToOne
{
    internal const string Since = DslVocabulary.Batch14Since, CounterKeyword = "counterAndKeywordOnUpToOne", ExileTapped = "exileTappedThenGainLife", ExileReturn = "exileUpToOneUntilOwnersEndStep",
        DestroyToken = "destroyUpToOneThenToken", OwnersEndStep = "ownersNextEndStep", ControlsEach = "controlsEach", TypesToken = "$cardTypes", NameToken = "$name";
    private const string One = ",\"quantity\":{\"kind\":\"upTo\",\"n\":1}", You = "{\"controller\":\"you\",\"of\":\"player\"}",
        CreatureUpToOne = "\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]" + One + "}";
    /// <summary>What a chosen target must also be, read through the characteristics view and its status (110.5), as it is chosen and again on resolution.</summary>
    private const string TappedCreature = "{\"of\":\"permanent\",\"state\":[\"tapped\"],\"types\":[\"Creature\"]}", ArtifactOrCreature = "{\"anyTypes\":[\"Artifact\",\"Creature\"],\"of\":\"permanent\"}";

    private static AbilityShapes.Shape S(string name, string kind, string effects) => new(name, kind, Since, JsonDocument.Parse(effects).RootElement.Clone());
    internal static IEnumerable<AbilityShapes.Shape> Shapes()
    {
        yield return S(CounterKeyword, "activated", "[{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":\"$n\"," + CreatureUpToOne + "},{\"node\":\"grantKeyword\",\"keyword\":\"$keyword\",\"duration\":\"untilEndOfTurn\"," + CreatureUpToOne + "}]") with { SharesTarget = true };
        yield return S(ExileTapped, "activated", "[{\"node\":\"moveZone\",\"destination\":\"exile\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"state\":[\"tapped\"]}},{\"node\":\"gainLife\",\"amount\":\"$n\",\"target\":" + You + "}]");
        yield return S(ExileReturn, "activated", "[{\"node\":\"moveZone\",\"destination\":\"exile\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"anyTypes\":[\"Artifact\",\"Creature\"]" + One
            + "}},{\"node\":\"moveZone\",\"destination\":\"battlefield\",\"target\":{\"of\":\"card\",\"ref\":\"movedByPreviousEffect\"},\"under\":\"owner\",\"delayUntil\":\"" + OwnersEndStep + "\"}]");
        yield return S(DestroyToken, "spell", "[{\"node\":\"destroy\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"anyOf\":[{\"types\":[\"Artifact\"]},{\"types\":[\"Enchantment\"]},{\"types\":[\"Creature\"],\"state\":[\"tapped\"]}]" + One
            + "}},{\"node\":\"createToken\",\"name\":\"" + NameToken + "\",\"types\":[\"Creature\"],\"subtypes\":\"" + LastingGrants.TypesToken + "\",\"power\":\"$nat\",\"toughness\":\"$n\",\"colors\":\"$otherColors\",\"keywords\":\"$keywords\",\"count\":\"$n\",\"target\":" + You
            + ",\"if\":{\"condition\":\"" + ControlsEach + "\",\"types\":\"" + TypesToken + "\"}}]") with { Targets = DslVocabulary.TargetArtifactEnchantmentOrTappedCreature };
    }

    /// <summary>The effects of one of these shapes, or null.</summary>
    internal static ImmutableArray<AbilityEffect>? Lower(string name, JsonElement ef) => name switch
    {
        CounterKeyword => ImmutableArray.Create(
            new AbilityEffect(CardEffect.AddCounters, ef[0].GetProperty("count").GetInt32(), 1, "creature", null, "p1p1", "targetCreature") { UpToOne = true },
            new AbilityEffect(CardEffect.GrantKeyword, 0, 1, "creature", null, null, "targetCreature", Keyword: ef[1].GetProperty("keyword").GetString(), Duration: "untilEndOfTurn") { UpToOne = true }),
        ExileTapped => ImmutableArray.Create(
            new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "permanent", null, null, "target", Destination: Zone.Exile, TargetQuality: TappedCreature),
            new AbilityEffect(CardEffect.GainLife, ef[1].GetProperty("amount").GetInt32(), 0, "", "you", null, "you")),
        ExileReturn => ImmutableArray.Create(
            new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "permanent", null, null, "target", Destination: Zone.Exile, TargetQuality: ArtifactOrCreature) { UpToOne = true },
            new AbilityEffect(CardEffect.MoveZoneTo, 0, 0, "", null, null, ZoneReturnWords.MovedByPreviousEffect, Destination: Zone.Battlefield, Under: "owner", DelayUntil: TurnStep.End) { OwnersStep = true }),
        DestroyToken => ImmutableArray.Create(
            new AbilityEffect(CardEffect.DestroyGroup, 0, 0, "", null, null, "targets") { UpToOne = true },
            new AbilityEffect(CardEffect.CreateToken, ef[1].GetProperty("count").GetInt32(), 0, "", "you", null, "you", // its TokenId: the loader's (Dsl.cs), which registers the token
                If: new EffectCondition(ControlsEach, Selector: "{\"controller\":\"you\",\"of\":\"permanent\",\"types\":" + ef[1].GetProperty("if").GetProperty("types").GetRawText() + "}"))),
        _ => null,
    };
    /// <summary>The most targets of a spell shape that says "up to one", as TargetRange reads it.</summary>
    internal static ComputedAmount Most => new("number", Plus: 1);

    /// <summary>What is left of an ability whose "up to one target" was none: everything that isn't about the target (115.6).</summary>
    internal static List<AbilityEffect> WithoutTarget(IEnumerable<AbilityEffect> effects) => effects.Where(e => e.TargetsRequired == 0 && e.Word != ZoneReturnWords.MovedByPreviousEffect).ToList();

    /// <summary>The words of an effect of these shapes, or null for any other.</summary>
    internal static string? Text(AbilityEffect e) => e switch
    {
        { Effect: CardEffect.AddCounters, UpToOne: true } => $"put {(e.Value == 1 ? "a +1/+1 counter" : $"{Describe.NumberWord(e.Value)} +1/+1 counters")} on up to one target creature",
        { Effect: CardEffect.GrantKeyword, UpToOne: true } => $"it gains {Describe.KeywordPhrase(e.Keyword!)} until end of turn",
        { Effect: CardEffect.DestroyGroup, UpToOne: true } => "destroy up to one target artifact, enchantment, or tapped creature",
        { Effect: CardEffect.MoveZoneTo, TargetQuality: TappedCreature } => "exile target tapped creature",
        { Effect: CardEffect.MoveZoneTo, UpToOne: true } => "exile up to one target artifact or creature",
        { Effect: CardEffect.MoveZoneTo, OwnersStep: true } => "return that card to the battlefield under its owner's control at the beginning of that player's next end step",
        _ => null,
    };
}

public sealed partial class GameEngine
{
    /// <summary>"If you control an artifact and an enchantment" (608.2c): one permanent that is both is enough (Wizards 2022-02-18).</summary>
    private bool ControlsEachType(int player, string selector)
        => EffectHooks.ParseSelectorCached(selector).Types.All(t => State.Battlefield.Any(id => State.Objects.TryGetValue(id, out var o) && Ctl(o, StoredCtl.Conditions) == player && EffectHooks.HasDerivedType(o, t, State, Cards)));
}
