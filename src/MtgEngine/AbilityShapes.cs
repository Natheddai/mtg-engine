using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>E10 (v0.42, D93; manifest `v06.abilityShapes`): effect lists that are judged and lowered whole. Each entry is a pattern over an
/// ability's `effects`: an object matches with exactly the same fields, an array with the same elements in order, and a string that starts
/// with '$' is a token (Tokens below). A listed ability needs no other rule: the checker accepts it, the reducer leaves it as it is, and
/// Lower gives the effect runner its list. The events that supply "that much" and "it" are checked for every ability (EventReferences).</summary>
internal static class AbilityShapes
{
    /// <summary>Targets: a spell shape's `targets` word. ModeOnly: judged whole only as a mode (the same effect alone is an older spell shape).</summary>
    internal sealed record Shape(string Name, string Kind, string Since, JsonElement Effects, string? Targets = null, bool ModeOnly = false)
    {
        /// <summary>D106, D108: every effect of the ability is about its one target.</summary>
        internal bool SharesTarget { get; init; }
    }
    private const string You = "{\"controller\":\"you\",\"of\":\"player\"}", Self = "{\"self\":true}", It = "{\"of\":\"permanent\",\"ref\":\"triggerObject\"}",
        ThatMuch = "{\"kind\":\"eventAmount\"}", ThisWay = "{\"kind\":\"discardedThisWay\"}",
        TargetCreature = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}", YourCreatures = "{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}",
        TheirCreatures = "{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}", YourPermanentsAll = "{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\"}",
        ThisTurn = "\"duration\":\"untilEndOfTurn\"";
    private const string CountersPattern = "\"node\":\"addCounters\",\"kind\":\"$counter\"";

    /// <summary>What a '$' string in a pattern stands for (manifest `abilityShapes.tokens`).</summary>
    internal static readonly SortedDictionary<string, string> Tokens = new(StringComparer.Ordinal)
    {
        ["$colors"] = "a non-empty array of colour letters (W U B R G C)",
        [LastingGrants.TypesToken] = "a non-empty array of different creature types (205.3m)",
        [UpToOne.TypesToken] = "a non-empty array of different permanent types (cardTypes and Planeswalker, not Instant or Sorcery)",
        [UpToOne.NameToken] = "a non-empty string",
        ["$counter"] = "a counter kind implemented in this kind of ability (p1p1 or a named one)",
        ["$counterRows"] = "a results table: rows {min, max (the last row may omit it), effects: [addCounters of a $counter, a $n, on self]}, in order, without overlap, within the die",
        [StackCopies.RowsToken] = "a results table: rows {min, max (the last row may omit it), effects}, in order, without overlap, a row above the die allowed; effects: [chooseNewTargets] or [chooseNewTargets, copySpell with newTargets choose], both on {of: spellOrAbility, mode: target, withTargets: true}",
        ["$die"] = "an integer, 2 or more",
        ["$generic"] = "an integer, 1 or more, or {kind: statOf, of: source, stat: power, toughness or manaValue}",
        ["$n"] = "an integer, 1 or more",
        ["$nat"] = "an integer, 0 or more",
        ["$otherColors"] = "a non-empty array of different colours (W U B R G)",
        ["$color"] = "a colour (W U B R G)",
        ["$damageEach"] = "a group of permanents damage is dealt to: a target the manifest's eachTarget lists for damage in a spell",
        ["$graveyardCard"] = "{of: card, zone: graveyard, mode: target} and optionally controller (you, opponent; none: anyone's) and types",
        ["$amount"] = "an integer, 1 or more, or an $x",
        ["$cardFilters"] = "a non-empty array of {of: card} and types or subtypes (non-empty arrays), one for each \"a [filter] card\"",
        ["$damageEachAnyOf"] = "{of: permanent, mode: each, anyOf: two or more members, each with any of types (Planeswalker too), subtypes, keywords and notKeywords (non-empty arrays)}",
        ["$namedCounter"] = "a plain counter name (namedCounters)",
        ["$mixColors"] = "two to five different colours (W U B R G)",
        ["$mixAmount"] = "an integer, 1 or more, an $x, {kind: count, of: $yourPermanents}, or {kind: total, stat: power, toughness or manaValue, of: {of: permanent} and any of controller (you, opponent), types, subtypes and attacking (true)}",
        ["$spendOnly"] = "{cast: {of: spell}} with, optionally, activate: {of: permanent} beside it; each and any of types, anyTypes, subtypes, anySubtypes (non-empty arrays of words)",
        ["$permanentCardInGraveyard"] = "{of: card, zone: graveyard, mode: target} with types: one of Artifact and Creature, or anyTypes: both; optionally controller: you or opponent",
        ["$copied"] = "{of: permanent, relation: host} (equipped creature), {of: permanent, ref: triggerObject} (\"it\") or {self: true}: as it is when the ability resolves, or as it last was on the battlefield",
        ["$mana"] = "a mana cost that resolutionPayment.pattern matches",
        ["$keywords"] = "a non-empty array of different $keyword",
        ["$leaves"] = "sacrifice or exile",
        ["$x"] = "{kind: x} and optionally plus and times, integers, 1 or more",
        ["$keyword"] = "a keyword without a parameter",
        ["$yourPermanents"] = "{of: permanent, controller: you} and any of types, subtypes ({chosen: creatureType} too)",
    };

    internal const string MixPrefix = "manaMix"; // D102
    internal static readonly ImmutableArray<Shape> All = Build();
    private static ImmutableArray<Shape> Build()
    {
        const string v = DslVocabulary.Batch10Since;
        Shape S(string name, string kind, string effects) => new(name, kind, v, JsonDocument.Parse(effects).RootElement.Clone());
        Shape M(string name, string kind, string effects) => S(name, kind, effects) with { Since = DslVocabulary.Batch11Since }; // modes and gift (D95)
        Shape W(string name, string effects) => S(name, "spell", effects) with { Since = DslVocabulary.Batch12Since }; // ways to pay (D101)
        string ExileCreature(string mode) => "[{\"node\":\"moveZone\",\"destination\":\"exile\",\"target\":{\"of\":\"permanent\",\"mode\":\"" + mode + "\",\"controller\":\"opponent\",\"types\":[\"Creature\"]}},{\"node\":\"search\",\"library\":\"exiledControllers\",\"filter\":{\"of\":\"card\",\"supertypes\":[\"Basic\"],\"types\":[\"Land\"]},\"destination\":\"battlefieldTapped\",\"shuffle\":\"after\"}]";
        // 106.1, 106.6, 500.5: "add N mana in any combination of [colours]", alone, spent only on something, kept until end of turn, or both; in a trigger and in an activated ability
        var mixes = from kind in new[] { "triggered", "activated" } from only in new[] { false, true } from kept in new[] { false, true }
            select S(MixPrefix + (kind == "triggered" ? "Triggered" : "") + (only ? "SpendOnly" : "") + (kept ? "Kept" : ""), kind, "[{\"node\":\"addMana\",\"target\":" + You + ",\"amount\":\"$mixAmount\",\"mix\":\"$mixColors\""
                + (only ? ",\"spendOnly\":\"$spendOnly\"" : "") + (kept ? ",\"keep\":\"untilEndOfTurn\"" : "") + "}]") with { Since = DslVocabulary.Batch13Since };
        return ImmutableArray.Create(
            // 106.4, 500.5: "add {R}{R}{R}{G}{G}{G}. Until end of turn, you don't lose this mana as steps and phases end."
            S("manaKept", "triggered", "[{\"node\":\"addMana\",\"target\":" + You + ",\"combinations\":[\"$colors\"],\"keep\":\"untilEndOfTurn\"}]"),
            // "that many" counters or cards: the damage dealt or the result rolled (603.2, 706.2)
            S("countersThatMany", "triggered", "[{" + CountersPattern + ",\"count\":" + ThatMuch + ",\"target\":" + Self + "}]"),
            S("countersThatManyOnIt", "triggered", "[{" + CountersPattern + ",\"count\":" + ThatMuch + ",\"target\":" + It + "}]"),
            S("drawThatMany", "triggered", "[{\"node\":\"draw\",\"count\":" + ThatMuch + ",\"target\":" + You + "}]"),
            // 118.12a: "draw N cards unless that player pays {X}": the event's player (eventReferences.playerEvents) may pay as it resolves
            S("drawUnlessPaid", "triggered", "[{\"node\":\"draw\",\"count\":\"$n\",\"target\":" + You + ",\"unless\":{\"player\":\"triggerPlayer\",\"pays\":{\"generic\":\"$generic\"}}}]"),
            // 706.4, 701.10e: "roll a dN. If the result is greater than the damage dealt or the result is M (or more), double the +1/+1 counters on it"
            S("rollThenDouble", "triggered", "[{\"node\":\"rollDice\",\"sides\":\"$die\",\"target\":" + You + "},{\"node\":\"doubleCounters\",\"kind\":\"p1p1\",\"target\":" + It
                + ",\"if\":{\"condition\":\"resultBeats\",\"amount\":" + ThatMuch + ",\"orAtLeast\":\"$n\"}}]"),
            // 701.9a, 608.2c, 608.2h, 702.195b: "you may discard your hand. Draw X cards, X = the cards discarded this way. If you have an enduring story, it deals X"
            S("discardHandDrawDamage", "triggered", "[{\"optional\":true,\"node\":\"discardHand\",\"target\":" + You + "},{\"node\":\"draw\",\"count\":" + ThisWay + ",\"target\":" + You
                + "},{\"node\":\"damage\",\"amount\":" + ThisWay + ",\"target\":{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"player\"},\"if\":{\"condition\":\"enduringStory\"}}]"),
            // 605.3b, 608.2h: "choose a color. Add an amount of mana of that color equal to the number of [permanents you control]"
            S("manaCounted", "activated", "[{\"node\":\"addMana\",\"target\":" + You + ",\"color\":\"$color\",\"orColors\":\"$otherColors\",\"amount\":{\"kind\":\"count\",\"of\":\"$yourPermanents\"}}]"),
            // 706.3a-b: a results table whose rows put counters on this permanent
            S("rollForCounters", "activated", "[{\"node\":\"rollDice\",\"sides\":\"$die\",\"target\":" + You + ",\"results\":\"$counterRows\"}]"),
            // 611.2c: "attacking creatures get +N/+N until end of turn", whoever controls them; the set is locked as it resolves
            S("pumpAttackers", "activated", "[{\"node\":\"pump\",\"power\":\"$nat\",\"toughness\":\"$nat\",\"duration\":\"untilEndOfTurn\",\"target\":{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"],\"attacking\":true}}]"),
            // 608.2h, 301.5: "equipped creature gets +N/+N until end of turn": the creature this is attached to as it resolves, or was as it left
            M("pumpEquipped", "activated", "[{\"node\":\"pump\",\"power\":\"$nat\",\"toughness\":\"$nat\"," + ThisTurn + ",\"target\":{\"of\":\"permanent\",\"relation\":\"host\"}}]"),
            // 115.2: "exile target card from a graveyard"
            M("exileGraveyardCard", "spell", "[{\"node\":\"moveZone\",\"destination\":\"exile\",\"target\":\"$graveyardCard\"}]") with { Targets = DslVocabulary.TargetCardInGraveyard },
            // 615.1a, 611.2c: "prevent all combat damage that would be dealt this turn to you and creatures you control"
            M("preventCombatDamageToYours", "spell", "[{\"node\":\"preventDamage\",\"amount\":\"all\",\"damageScope\":\"combat\"," + ThisTurn + ",\"target\":" + You + ",\"also\":" + YourCreatures + "}]") with { Targets = "none" },
            // 509.1c, 611.2c: "target creature gets +N/+N and gains [keyword] until end of turn. All creatures your opponents control able to block that creature this turn do so."
            M("pumpAllMustBlock", "spell", "[{\"node\":\"pump\",\"power\":\"$nat\",\"toughness\":\"$nat\"," + ThisTurn + ",\"target\":" + TargetCreature + "},{\"node\":\"grantKeyword\",\"keyword\":\"$keyword\"," + ThisTurn + ",\"target\":" + TargetCreature
                + "},{\"node\":\"mustBlock\"," + ThisTurn + ",\"by\":" + TheirCreatures + ",\"target\":" + TargetCreature + "}]") with { Targets = "targetCreature" },
            // 702.11c, 702.174j: "you and permanents you control gain hexproof until end of turn. If the gift was promised, permanents you control also gain [keyword]"
            M("youAndYoursHexproof", "spell", "[{\"node\":\"grantKeyword\",\"keyword\":\"hexproof\"," + ThisTurn + ",\"target\":" + You + "},{\"node\":\"grantKeyword\",\"keyword\":\"hexproof\"," + ThisTurn + ",\"target\":" + YourPermanentsAll
                + "},{\"node\":\"grantKeyword\",\"keyword\":\"$keyword\"," + ThisTurn + ",\"target\":" + YourPermanentsAll + ",\"if\":{\"condition\":\"giftPromised\"}}]") with { Targets = "none" },
            // "N damage to each [group]", as a mode
            M("damageEach", "spell", "[{\"node\":\"damage\",\"amount\":\"$amount\",\"target\":\"$damageEach\"}]") with { Targets = "none", ModeOnly = true },
            // "N damage to each creature without flying and each planeswalker" (120.3): one group, two kinds of permanent
            M("damageEachAnyOf", "spell", "[{\"node\":\"damage\",\"amount\":\"$amount\",\"target\":\"$damageEachAnyOf\"}]") with { Targets = "none" },
            // 107.3a, 601.2c: "destroy up to X target artifacts and/or enchantments"
            M("destroyUpToX", "spell", "[{\"node\":\"destroy\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"anyTypes\":[\"Artifact\",\"Enchantment\"],\"quantity\":{\"kind\":\"upTo\",\"n\":{\"kind\":\"x\"}}}}]") with { Targets = DslVocabulary.TargetArtifactOrEnchantment },
            // 701.20a, 608.2c: "reveal the top X plus one cards. Choose a [filter] card and/or a [filter] card from among them. Put them into your hand (or, if X is N or more,
            // onto the battlefield) and the rest on the bottom in a random order"
            M("revealChoose", "spell", "[{\"node\":\"lookTop\",\"count\":\"$x\",\"reveal\":true,\"take\":{\"each\":\"$cardFilters\",\"atLeast\":\"$nat\"},\"destination\":\"hand\",\"alternative\":{\"destination\":\"battlefield\",\"if\":{\"condition\":\"compare\","
                + "\"left\":{\"kind\":\"x\"},\"op\":\"atLeast\",\"right\":\"$n\"}},\"rest\":\"bottomRandom\"}]") with { Targets = "none" },
            // 701.23i, 608.2f: "exile target creature you don't control. For each creature exiled this way, its controller searches for a basic land card. Those players put those
            // cards onto the battlefield tapped, then shuffle", and the same with "each" (702.96a)
            W("exileTargetForLand", ExileCreature("target")) with { Targets = DslVocabulary.TargetCreatureYouDontControl }, W("exileEachForLands", ExileCreature("each")) with { Targets = "none" },
            // 609.7b, 615.1a: "prevent all damage that sources of the color of your choice would deal this turn"
            W("preventDamageFromColor", "[{\"node\":\"choose\",\"choice\":\"color\"},{\"node\":\"preventDamage\",\"amount\":\"all\"," + ThisTurn + ",\"source\":{\"of\":\"any\",\"colors\":[{\"chosen\":\"color\"}]}}]") with { Targets = "none" })
            // 122.1: an activated ability that puts N [name] counters on its own permanent (Crucible of the Spirit Dragon)
            .Add(S("putNamedCounters", "activated", "[{\"node\":\"addCounters\",\"kind\":\"$namedCounter\",\"count\":\"$n\",\"target\":{\"self\":true}}]") with { Since = DslVocabulary.Batch13Since }).AddRange(mixes)
            // 107.3f, 118.12, 608.2g, 701.20a: "you may pay {X}. If you do, reveal the top X cards of your library, put all [filter] and [filter] cards from among them into your hand, then put
            // the rest on the bottom of your library in a random order" (Depala, Pilot Exemplar)
            .Add(S("payXRevealTakeAll", "triggered", "[{\"node\":\"pay\",\"mana\":\"{X}\",\"optional\":true},{\"node\":\"lookTop\",\"count\":{\"kind\":\"x\"},\"reveal\":true,\"take\":{\"all\":\"$cardFilters\"},"
                + "\"destination\":\"hand\",\"rest\":\"bottomRandom\",\"ifYouDid\":true}]") with { Since = DslVocabulary.Batch13Since })
            // 707.2, 707.9b, 603.7: "create a token that's a copy of [the equipped creature, it or this]", and what is said of that token
            .AddRange(CopyTokens.Shapes()).Add(Unblocked.Shape).Add(Goad.Shape).Add(AttachCreated.GroupShape) // D105
            .Add(LastingGrants.Shape) // D106
            .AddRange(UpToOne.Shapes()).AddRange(EachPlayerChoice.Shapes()) // D108
            .AddRange(PumpAndKeyword.Shapes()).Add(LibraryDepth.Shape) // D109
            .AddRange(Hideaway.Shapes()).Add(Monarch.Shape) // D110, D112
            .AddRange(StackCopies.Shapes()).Add(AttackDuties.Shape).AddRange(Sagas.Shapes()).AddRange(Prepared.Shapes()); // D116, D117, D118, D119
    }

    private static bool Str(JsonElement e, string f, out string s) { s = ""; if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(f, out var v) || v.ValueKind != JsonValueKind.String) return false; s = v.GetString()!; return true; }
    private static bool IsInt(JsonElement v, int least) => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) && n >= least;
    private static bool Letters(JsonElement v, string of, bool distinct) => v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0
        && v.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String && x.GetString()!.Length == 1 && of.Contains(x.GetString()!, StringComparison.Ordinal))
        && (!distinct || v.EnumerateArray().Select(x => x.GetString()).Distinct().Count() == v.GetArrayLength());

    private static bool Matches(JsonElement p, JsonElement v, JsonElement effects)
    {
        if (p.ValueKind == JsonValueKind.String && p.GetString() is { Length: > 1 } tok && tok[0] == '$')
            return tok switch
            {
                "$n" => IsInt(v, 1),
                "$nat" => IsInt(v, 0),
                "$amount" => IsInt(v, 1) || X(v),
                "$x" => X(v),
                "$namedCounter" => v.ValueKind == JsonValueKind.String && NamedCounters.IsNamed(v.GetString()!),
                "$mixColors" => Letters(v, "WUBRG", true) && v.GetArrayLength() >= 2,
                "$mixAmount" => IsInt(v, 1) || X(v) || v.ValueKind == JsonValueKind.Object && v.EnumerateObject().Count() == 2 && Str(v, "kind", out var ck) && ck == "count" && v.TryGetProperty("of", out var cof) && YourPermanents(cof)
                    || Str(v, "kind", out var tk) && tk == "total" && v.EnumerateObject().Count() == 3 && Str(v, "stat", out var ts) && ts is "power" or "toughness" or "manaValue" && v.TryGetProperty("of", out var tof) && TotalOf(tof),
                "$spendOnly" => v.ValueKind == JsonValueKind.Object && v.TryGetProperty("cast", out var sc) && Spent(sc, "spell") && v.EnumerateObject().All(p => p.Name == "cast" || p.Name == "activate" && Spent(p.Value, "permanent")),
                "$cardFilters" => Words(v, f => f.ValueKind == JsonValueKind.Object && Str(f, "of", out var fo) && fo == "card" && f.EnumerateObject().Count() > 1
                    && f.EnumerateObject().All(p => p.Name == "of" || p.Name == "types" && Words(p.Value, CardType) || p.Name == "subtypes" && Words(p.Value, Text))),
                "$damageEachAnyOf" => v.ValueKind == JsonValueKind.Object && v.EnumerateObject().Count() == 3 && Str(v, "of", out var ao) && ao == "permanent" && Str(v, "mode", out var am) && am == "each"
                    && v.TryGetProperty("anyOf", out var any) && Words(any, m => m.ValueKind == JsonValueKind.Object && m.EnumerateObject().Any() && m.EnumerateObject().All(p => p.Name == "types" && Words(p.Value, t => CardType(t) || t.ValueKind == JsonValueKind.String && t.GetString() == "Planeswalker")
                        || p.Name == "subtypes" && Words(p.Value, Text) || p.Name is "keywords" or "notKeywords" && Words(p.Value, k => k.ValueKind == JsonValueKind.String && DslVocabulary.IsKeyword(k.GetString()!, true)))) && any.GetArrayLength() >= 2,
                LastingGrants.TypesToken => Words(v, t => t.ValueKind == JsonValueKind.String && GameEngine.CreatureTypeNames.Contains(SubtypeTable.Normalize(t.GetString()!))) && v.EnumerateArray().Select(t => t.GetString()).Distinct().Count() == v.GetArrayLength(),
                UpToOne.TypesToken => Words(v, t => t.ValueKind == JsonValueKind.String && t.GetString() is not ("Instant" or "Sorcery") && (t.GetString() == Planeswalkers.Type || CardType(t))) && v.EnumerateArray().Select(t => t.GetString()).Distinct().Count() == v.GetArrayLength(),
                UpToOne.NameToken => Text(v) && v.GetString()!.Trim().Length > 0,
                "$die" => IsInt(v, 2),
                "$generic" => IsInt(v, 1) || v.ValueKind == JsonValueKind.Object && v.EnumerateObject().Count() == 3 && Str(v, "kind", out var gk) && gk == "statOf"
                    && Str(v, "of", out var go) && go == "source" && Str(v, "stat", out var gs) && gs is "power" or "toughness" or "manaValue",
                "$color" => v.ValueKind == JsonValueKind.String && v.GetString()!.Length == 1 && "WUBRG".Contains(v.GetString()!, StringComparison.Ordinal),
                "$otherColors" => Letters(v, "WUBRG", true),
                "$colors" => Letters(v, "WUBRGC", false),
                "$counter" => v.ValueKind == JsonValueKind.String && (v.GetString() == "p1p1" || NamedCounters.IsNamed(v.GetString()!)),
                "$damageEach" => V06Tables.IsDamageEachShape(v) && !v.EnumerateObject().Any(p => p.Value.ValueKind == JsonValueKind.Array && p.Value.GetArrayLength() == 0),
                "$graveyardCard" => GraveyardCard(v),
                "$keyword" => Keyword(v),
                "$yourPermanents" => YourPermanents(v),
                "$permanentCardInGraveyard" => Prepared.IsCopiedCard(v),
                "$copied" => CopyTokens.Word(v) != null,
                "$mana" => v.ValueKind == JsonValueKind.String && System.Text.RegularExpressions.Regex.IsMatch(v.GetString()!, E8bLists.PayPattern),
                "$keywords" => Words(v, Keyword) && v.EnumerateArray().Select(k => k.GetString()).Distinct().Count() == v.GetArrayLength(),
                "$leaves" => v.ValueKind == JsonValueKind.String && v.GetString() is CopyTokens.Sacrifice or CopyTokens.Exile,
                StackCopies.RowsToken => StackCopies.Rows(v),
                "$counterRows" => CounterRows(v, effects[0].TryGetProperty("sides", out var sd) && sd.ValueKind == JsonValueKind.Number && sd.TryGetInt32(out int sides) ? sides : 0),
                _ => throw new InvalidOperationException($"abilityShapes: token '{tok}' has no reader"),
            };
        if (p.ValueKind != v.ValueKind) return false;
        switch (p.ValueKind)
        {
            case JsonValueKind.Object:
                return p.EnumerateObject().Count() == v.EnumerateObject().Count() && p.EnumerateObject().All(f => v.TryGetProperty(f.Name, out var w) && Matches(f.Value, w, effects));
            case JsonValueKind.Array:
                return p.GetArrayLength() == v.GetArrayLength() && p.EnumerateArray().Zip(v.EnumerateArray()).All(x => Matches(x.First, x.Second, effects));
            default: return JsonElement.DeepEquals(p, v);
        }
    }
    /// <summary>D108: one object against one pattern (WholeStatics).</summary>
    internal static bool Fits(JsonElement pattern, JsonElement v) => Matches(pattern, v, v);
    private static bool CardType(JsonElement x) => x.ValueKind == JsonValueKind.String && DslVocabulary.CardTypeNames.Contains(x.GetString()!);
    private static bool Keyword(JsonElement v) => v.ValueKind == JsonValueKind.String && DslVocabulary.IsKeyword(v.GetString()!, true) && !DslVocabulary.OwnKeywords.Contains(v.GetString()!) && !DslVocabulary.ParamKeywords.Contains(v.GetString()!) && v.GetString() != "ward" && !v.GetString()!.Contains(':');
    private static bool Text(JsonElement x) => x.ValueKind == JsonValueKind.String && x.GetString()!.Length > 0;
    private static bool X(JsonElement v) => XAmounts.IsX(v) && v.EnumerateObject().All(p => p.Name == "kind" || p.Name is "plus" or "times" && IsInt(p.Value, 1));
    /// <summary>D96: the most targets of a listed "up to X target" shape's effects, or null.</summary>
    internal static ComputedAmount? UpToOf(JsonElement effects) => Of("spell", effects)?.Name is var name && name == UpToOne.DestroyToken ? UpToOne.Most : name == "destroyUpToX" ? ComputedAmount.FromJson(effects[0].GetProperty("target").GetProperty("quantity").GetProperty("n")) : null;
    private static bool GraveyardCard(JsonElement v)
        => Str(v, "of", out var of) && of == "card" && Str(v, "zone", out var z) && z == "graveyard" && Str(v, "mode", out var m) && m == "target"
           && v.EnumerateObject().All(f => f.Name is "of" or "zone" or "mode" || f.Name == "controller" && f.Value.ValueKind == JsonValueKind.String && f.Value.GetString() is "you" or "opponent"
               || f.Name == "types" && Words(f.Value, x => x.ValueKind == JsonValueKind.String && DslVocabulary.CardTypeNames.Contains(x.GetString()!)));
    private static bool TotalOf(JsonElement v)
        => Str(v, "of", out var of) && of == "permanent" && v.EnumerateObject().All(f => f.Name == "of" || f.Name == "types" && Words(f.Value, CardType) || f.Name == "subtypes" && Words(f.Value, Text)
            || f.Name == "controller" && f.Value.ValueKind == JsonValueKind.String && f.Value.GetString() is "you" or "opponent" || f.Name == "attacking" && f.Value.ValueKind == JsonValueKind.True);
    private static bool Spent(JsonElement v, string what)
        => Str(v, "of", out var of) && of == what && v.EnumerateObject().All(f => f.Name == "of" || f.Name is "types" or "anyTypes" && Words(f.Value, CardType) || f.Name is "subtypes" or "anySubtypes" && Words(f.Value, Text));
    internal static bool YourPermanents(JsonElement v)
        => Str(v, "of", out var of) && of == "permanent" && Str(v, "controller", out var c) && c == "you"
           && v.EnumerateObject().All(f => f.Name is "of" or "controller"
               || f.Name == "types" && Words(f.Value, x => x.ValueKind == JsonValueKind.String && DslVocabulary.CardTypeNames.Contains(x.GetString()!))
               || f.Name == "subtypes" && Words(f.Value, x => x.ValueKind == JsonValueKind.String && x.GetString()!.Length > 0
                   || x.ValueKind == JsonValueKind.Object && x.EnumerateObject().Count() == 1 && Str(x, "chosen", out var ch) && ch == "creatureType"));
    private static bool Words(JsonElement v, Func<JsonElement, bool> ok) => v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0 && v.EnumerateArray().All(ok);
    private static readonly JsonElement CounterRow = JsonDocument.Parse("[{" + CountersPattern + ",\"count\":\"$n\",\"target\":" + Self + "}]").RootElement.Clone();
    private static bool CounterRows(JsonElement v, int sides)
    {
        if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() == 0) return false;
        int last = 0;
        foreach (var r in v.EnumerateArray())
        {
            if (last == int.MaxValue || r.ValueKind != JsonValueKind.Object || r.EnumerateObject().Any(f => f.Name is not ("min" or "max" or "effects"))) return false;
            if (!r.TryGetProperty("min", out var mn) || !IsInt(mn, last + 1) || mn.GetInt32() > sides || !r.TryGetProperty("effects", out var ef) || !Matches(CounterRow, ef, ef)) return false;
            if (!r.TryGetProperty("max", out var mx)) { last = int.MaxValue; continue; }
            if (!IsInt(mx, mn.GetInt32()) || mx.GetInt32() > sides) return false;
            last = mx.GetInt32();
        }
        return true;
    }

    /// <summary>The listed shape these effects are, or null.</summary>
    internal static Shape? Of(string kind, JsonElement effects, string? targets = null, bool mode = false)
        => effects.ValueKind != JsonValueKind.Array || effects.GetArrayLength() == 0 ? null
            : All.FirstOrDefault(s => s.Kind == kind && (targets == null || s.Targets == targets) && (mode || !s.ModeOnly) && Matches(s.Effects, effects, effects));

    internal static bool Any(JsonElement effects, bool mode = false) => Of("triggered", effects) != null || Of("activated", effects) != null || Of("spell", effects, mode: mode) != null;

    /// <summary>The effects the runner runs, in order (608.2c).</summary>
    internal static ImmutableArray<AbilityEffect> Lower(Shape shape, JsonElement ef)
    {
        JsonElement e = ef[0];
        int N(JsonElement x, string f) => x.GetProperty(f).GetInt32();
        var that = new ComputedAmount("eventAmount");
        AbilityEffect Roll(ImmutableArray<DiceRow>? rows = null) => new(CardEffect.RollDice, 1, 0, "", "you", null, "you", Sides: N(e, "sides"), Results: rows);
        AbilityEffect Counters(JsonElement x, string word, ComputedAmount? amount) => new(CardEffect.AddCounters, amount == null ? N(x, "count") : 0, 0, "", null, x.GetProperty("kind").GetString(), word, Amount: amount);
        ManaColor C(JsonElement x) => DslLoader.ColorOf(x.GetString()!)!.Value;
        if (shape.Name.StartsWith(MixPrefix, StringComparison.Ordinal)) // D102
        {
            var n = e.GetProperty("amount"); string? Only(string f) => e.TryGetProperty("spendOnly", out var o) && o.TryGetProperty(f, out var s) ? s.GetRawText() : null;
            return ImmutableArray.Create(new AbilityEffect(CardEffect.AddMana, n.ValueKind == JsonValueKind.Number ? n.GetInt32() : 0, 0, "", "you", null, "you", Mix: e.GetProperty("mix").EnumerateArray().Select(C).ToImmutableArray(),
                Amount: n.ValueKind == JsonValueKind.Number ? null : ComputedAmount.FromJson(n), SpendOnlyCast: Only("cast"), SpendOnlyActivate: Only("activate"), KeepMana: e.TryGetProperty("keep", out _)));
        }
        if (shape.Name.StartsWith(CopyTokens.Prefix, StringComparison.Ordinal) || shape.Name.StartsWith(CopyTokens.PayPrefix, StringComparison.Ordinal)) return CopyTokens.Lower(ef); // D104
        if (UpToOne.Lower(shape.Name, ef) is { } one) return one; // D108
        if (EachPlayerChoice.Lower(shape.Name, ef) is { } each) return each;
        if (PumpAndKeyword.Lower(shape.Name, ef) is { } both) return both; // D109
        if (LibraryDepth.Lower(shape.Name, ef) is { } deep) return deep;
        if (Hideaway.Lower(shape.Name, ef) is { } hidden) return hidden; // D110
        if (Monarch.Lower(shape.Name) is { } crown) return crown; // D112
        if (StackCopies.Lower(shape.Name, ef) is { } onStack) return onStack; // D116
        if (AttackDuties.Lower(shape.Name, ef) is { } roll) return roll; // D117
        if (Sagas.Lower(shape.Name, ef) is { } chapter) return chapter; // D118
        if (Prepared.Lower(shape.Name, ef) is { } prepared) return prepared; // D119
        switch (shape.Name) { case Unblocked.ShapeName: return Unblocked.Lower(); case Goad.ShapeName: return Goad.Lower(); case AttachCreated.GroupShapeName: return AttachCreated.LowerGroup(e); case LastingGrants.ShapeName: return LastingGrants.Lower(ef); } // D105
        if (shape.Name == "putNamedCounters") return ImmutableArray.Create(new AbilityEffect(CardEffect.AddCounters, e.GetProperty("count").GetInt32(), 0, "", null, e.GetProperty("kind").GetString(), "self"));
        switch (shape.Name)
        {
            case "manaKept":
                var list = e.GetProperty("combinations")[0].EnumerateArray().Select(C).ToImmutableArray();
                return ImmutableArray.Create(new AbilityEffect(CardEffect.AddMana, list.Length, 0, "", "you", null, "you", Combinations: ImmutableArray.Create(list), KeepMana: true));
            case "countersThatMany": return ImmutableArray.Create(Counters(e, "self", that));
            case "countersThatManyOnIt": return ImmutableArray.Create(Counters(e, "triggerObject", that));
            case "drawThatMany": return ImmutableArray.Create(new AbilityEffect(CardEffect.DrawCards, 0, 0, "", "you", null, "you", Amount: that));
            case "drawUnlessPaid":
                var pays = e.GetProperty("unless").GetProperty("pays").GetProperty("generic");
                return ImmutableArray.Create(new AbilityEffect(CardEffect.DrawCards, N(e, "count"), 0, "", "you", null, "you", Unless: pays.ValueKind == JsonValueKind.Number
                    ? new UnlessPays("triggerPlayer", Mana: $"{{{pays.GetInt32()}}}") : new UnlessPays("triggerPlayer", Generic: ComputedAmount.FromJson(pays))));
            case "rollThenDouble":
                return ImmutableArray.Create(Roll(), new AbilityEffect(CardEffect.DoubleCounters, 0, 0, "", null, "p1p1", "triggerObject",
                    If: new EffectCondition("resultBeats", Left: new ComputedAmount("diceResult"), Right: that, RightN: N(ef[1].GetProperty("if"), "orAtLeast"))));
            case "discardHandDrawDamage":
                var x = new ComputedAmount("discardedThisWay");
                return ImmutableArray.Create(new AbilityEffect(CardEffect.DiscardHand, 0, 0, "", "you", null, "you", Optional: true),
                    new AbilityEffect(CardEffect.DrawCards, 0, 0, "", "you", null, "you", Amount: x),
                    new AbilityEffect(CardEffect.DamageAny, 0, 0, "", "eachOpponent", null, "eachOpponent", Amount: x, If: new EffectCondition("enduringStory")));
            case "manaCounted":
                return ImmutableArray.Create(new AbilityEffect(CardEffect.AddMana, 0, 0, "", "you", null, "you",
                    Choice: e.GetProperty("orColors").EnumerateArray().Select(C).Prepend(C(e.GetProperty("color"))).Distinct().ToImmutableArray(),
                    Amount: new ComputedAmount("count", Selectors.Parse(e.GetProperty("amount").GetProperty("of")))));
            case "rollForCounters":
                return ImmutableArray.Create(Roll(e.GetProperty("results").EnumerateArray().Select(r => new DiceRow(N(r, "min"), r.TryGetProperty("max", out var m) ? m.GetInt32() : null,
                    ImmutableArray.Create(Counters(r.GetProperty("effects")[0], "self", null)))).ToImmutableArray()));
            case "pumpAttackers":
                return ImmutableArray.Create(new AbilityEffect(CardEffect.Pump, 0, 0, "", null, null, "group", Power: N(e, "power"), Toughness: N(e, "toughness"), Duration: "untilEndOfTurn",
                    GroupSelector: e.GetProperty("target").GetRawText()));
            case "pumpEquipped":
                return ImmutableArray.Create(new AbilityEffect(CardEffect.Pump, 0, 0, "", null, null, "equippedCreature", Power: N(e, "power"), Toughness: N(e, "toughness"), Duration: "untilEndOfTurn"));
            case "exileGraveyardCard":
                var gy = System.Text.Json.Nodes.JsonNode.Parse(e.GetProperty("target").GetRawText())!.AsObject(); gy.Remove("zone"); gy.Remove("mode");
                return ImmutableArray.Create(new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "card", null, null, DslVocabulary.TargetCardInGraveyard, Destination: Zone.Exile, GroupSelector: gy.ToJsonString()));
            case "preventCombatDamageToYours":
                return ImmutableArray.Create(new AbilityEffect(CardEffect.PreventDamageShield, 0, 0, "", null, null, "youAndGroup", GroupSelector: e.GetProperty("also").GetRawText()));
            case "pumpAllMustBlock":
                return ImmutableArray.Create(new AbilityEffect(CardEffect.Pump, 0, 1, "creature", null, null, "targetCreature", Power: N(e, "power"), Toughness: N(e, "toughness"), Duration: "untilEndOfTurn"),
                    new AbilityEffect(CardEffect.GrantKeyword, 0, 1, "creature", null, null, "targetCreature", Keyword: ef[1].GetProperty("keyword").GetString(), Duration: "untilEndOfTurn"),
                    new AbilityEffect(CardEffect.MustBlock, 0, 1, "creature", null, null, "targetCreature", GroupSelector: ef[2].GetProperty("by").GetRawText()));
            case "youAndYoursHexproof":
                AbilityEffect Yours(int i) => new(CardEffect.GrantKeyword, 0, 0, "", null, null, "group", Keyword: ef[i].GetProperty("keyword").GetString(), Duration: "untilEndOfTurn", GroupSelector: ef[i].GetProperty("target").GetRawText());
                return ImmutableArray.Create(new AbilityEffect(CardEffect.GrantKeyword, 0, 0, "", "you", null, "you", Keyword: Keywords.Hexproof, Duration: "untilEndOfTurn"),
                    Yours(1), Yours(2) with { If = new EffectCondition(ModesShape.GiftPromised) });
            case "damageEach" or "damageEachAnyOf":
                var dam = e.GetProperty("amount"); bool dx = XAmounts.IsX(dam);
                return ImmutableArray.Create(new AbilityEffect(CardEffect.DamageAny, dx ? 0 : N(e, "amount"), 0, "", null, null, "group", GroupSelector: e.GetProperty("target").GetRawText(), Amount: dx ? ComputedAmount.FromJson(dam) : null));
            case "destroyUpToX": // 701.8: every chosen target that is still legal, together
                return ImmutableArray.Create(new AbilityEffect(CardEffect.DestroyGroup, 0, 0, "", null, null, "targets"));
            case "revealChoose":
                var tk = e.GetProperty("take"); var alt = e.GetProperty("alternative").GetProperty("if");
                return ImmutableArray.Create(new AbilityEffect(CardEffect.LookTop, 0, 0, "", "you", null, "bottomRandom", Amount: ComputedAmount.FromJson(e.GetProperty("count")),
                    Take: new LookTake(tk.GetProperty("each").EnumerateArray().Select(f => f.GetRawText()).ToImmutableArray(), N(tk, "atLeast"), new EffectCondition("compare", Left: ComputedAmount.FromJson(alt.GetProperty("left")), Op: "atLeast", RightN: N(alt, "right")))));
            case "payXRevealTakeAll": // D103
                return ImmutableArray.Create(new AbilityEffect(CardEffect.PayMana, 0, 0, "", "you", null, GameEngine.PayX, Optional: true),
                    new AbilityEffect(CardEffect.LookTop, 0, 0, "", "you", null, "bottomRandom", Amount: ComputedAmount.FromJson(ef[1].GetProperty("count")), IfYouDid: true,
                        Take: new LookTake(ef[1].GetProperty("take").GetProperty("all").EnumerateArray().Select(f => f.GetRawText()).ToImmutableArray(), 0) { All = true }));
            case "preventDamageFromColor": // D101: chosen as it resolves (608.2d)
                return ImmutableArray.Create(new AbilityEffect(CardEffect.ChooseWord, 0, 0, "", null, null, "color"), new AbilityEffect(CardEffect.PreventDamageShield, 0, 0, "", null, null, GameEngine.PreventChosenColor));
            case "exileTargetForLand" or "exileEachForLands": // D101
                var lands = new SearchSpec(Selectors.Parse(ef[1].GetProperty("filter")), 0, 1, false, ImmutableArray.Create(new SearchSlot(-1, "battlefieldTapped")), "after", DslVocabulary.ExiledControllers);
                return ImmutableArray.Create(shape.Name == "exileEachForLands" ? new AbilityEffect(CardEffect.MoveZoneTo, 0, 0, "", null, null, "group", Destination: Zone.Exile, GroupSelector: e.GetProperty("target").GetRawText())
                    : new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "creature", null, null, DslVocabulary.TargetCreatureYouDontControl, Destination: Zone.Exile), new AbilityEffect(CardEffect.Search, 0, 0, "", null, null, DslVocabulary.ExiledControllers, Search: lands));
            default: throw new InvalidOperationException($"ability shape '{shape.Name}' has no lowering");
        }
    }

    internal static object Manifest => new Dictionary<string, object>
    {
        ["since"] = DslVocabulary.Batch10Since,
        ["tokens"] = Tokens,
        ["shapes"] = All.Select(s => new Dictionary<string, object> { ["name"] = s.Name, ["kind"] = s.Kind, ["since"] = s.Since, ["effects"] = s.Effects }.With("targets", s.Targets).With("modeOnly", s.ModeOnly ? true : null)).ToArray(),
    };
}

internal static class AbilityShapeRows
{
    internal static Dictionary<string, object> With(this Dictionary<string, object> d, string key, object? value) { if (value != null) d[key] = value; return d; }
}

/// <summary>E10 (603.2, 608.2h; manifest `v06.eventReferences`): what a trigger's event supplies to its effects: an amount ("that much", "the
/// result") and an object ("it", "that creature"). An ability that reads one its event doesn't supply is refused by name, in every version and
/// wherever the reference stands: it used to load and do 1 or nothing.</summary>
internal static class EventReferences
{
    internal static readonly string[] AmountEvents = { "dealsDamage", "isDealtDamage", "rollsDice" };
    /// <summary>Events whose object is a permanent (or, for dies and leavesBattlefield, the permanent it was).</summary>
    internal static readonly string[] ObjectEvents = { "attacks", "attacksUnblocked", "becomesBlocked", "becomesTapped", "becomesTarget", "blocks", "dealsDamage", "dies", "entersBattlefield", "isDealtDamage", "leavesBattlefield" };

    /// <summary>Events whose player "that player" may pay (118.12a): the caster, or whoever controls the spell or ability that targets.</summary>
    internal static readonly string[] PlayerEvents = { "becomesTarget", "castSpell" };

    /// <summary>addMana fields a triggered ability would ignore outside a listed shape (manifest `v06.triggerAddManaNot`).</summary>
    internal static readonly string[] TriggerAddManaNot = { "combinations", "couldProduce", "keep", "orColors", "rider", "spendOnly" };

    /// <param name="statOfIt">"its power" exists in this version (v0.30); before, the amount itself is refused as unimplemented.</param>
    internal static string? Refusal(string kind, JsonElement ability, bool statOfIt)
    {
        if (!ability.TryGetProperty("effects", out var ef)) return null;
        bool payer = Uses(ef, "player", "triggerPlayer");
        bool amount = Uses(ef, "kind", "eventAmount"), it = Uses(ef, "ref", "triggerObject") || statOfIt && UsesStatOfIt(ef);
        if (!amount && !it && !payer) return null;
        if (kind != "triggered") return payer ? "unless 'that player' pays needs a triggered ability" : amount ? "eventAmount ('that much') needs a triggered ability" : "triggerObject ('it') needs a triggered ability";
        if (!ability.TryGetProperty("trigger", out var tr) || tr.ValueKind != JsonValueKind.Object || !tr.TryGetProperty("on", out var onEl) || onEl.ValueKind != JsonValueKind.String) return null; // refused elsewhere
        string on = onEl.GetString()!;
        var events = new List<string> { on };
        if (tr.TryGetProperty("orOn", out var or) && or.ValueKind == JsonValueKind.Array) events.AddRange(or.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!));
        if (amount && events.FirstOrDefault(x => !AmountEvents.Contains(x)) is string noAmount) return $"eventAmount ('that much'): the event '{noAmount}' supplies no amount";
        if (payer && events.FirstOrDefault(x => !PlayerEvents.Contains(x)) is string noPlayer) return $"unless 'that player' pays: the event '{noPlayer}' supplies no player";
        // the permanent's own trigger names itself with {self: true}; "it" is another object, or the other creature of a block (partner)
        if (it && !tr.TryGetProperty("partner", out _) && !(tr.TryGetProperty("source", out var src) && src.ValueKind == JsonValueKind.Object && !src.TryGetProperty("self", out _)))
            return "triggerObject ('it') needs a trigger that watches other permanents, or a partner";
        if (it && events.FirstOrDefault(x => !ObjectEvents.Contains(x)) is string noObject) return $"triggerObject ('it'): the event '{noObject}' supplies no object";
        return null;
    }
    /// <summary>The reduced effect's count, or castFree's limit, is eventAmount (`computedAmounts.count`, `.manaValue`).</summary>
    internal static bool CountsThatMuch(JsonElement e)
        => e.TryGetProperty("computedAmounts", out var c) && c.ValueKind == JsonValueKind.Object && (c.TryGetProperty("count", out var a) || c.TryGetProperty("manaValue", out a)) && a.ValueKind == JsonValueKind.Object
           && a.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() == "eventAmount";
    private static bool Uses(JsonElement v, string field, string word) => v.ValueKind switch
    {
        JsonValueKind.Array => v.EnumerateArray().Any(x => Uses(x, field, word)),
        JsonValueKind.Object => v.EnumerateObject().Any(p => p.Name == field && p.Value.ValueKind == JsonValueKind.String && p.Value.GetString() == word || p.Name != "ability" && Uses(p.Value, field, word)),
        _ => false,
    };
    private static bool UsesStatOfIt(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Array => v.EnumerateArray().Any(UsesStatOfIt),
        JsonValueKind.Object => v.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() == "statOf"
                && v.TryGetProperty("of", out var o) && o.ValueKind == JsonValueKind.String && o.GetString() == "triggerObject"
            || v.EnumerateObject().Any(p => p.Name != "ability" && UsesStatOfIt(p.Value)),
        _ => false,
    };
    internal static object Manifest => new Dictionary<string, object> { ["amountEvents"] = AmountEvents, ["objectEvents"] = ObjectEvents, ["playerEvents"] = PlayerEvents };
}
