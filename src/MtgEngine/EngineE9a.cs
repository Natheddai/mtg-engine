// E9a (0.3.57, schema v0.40, ruling ENGINE-2026-12-23-e9a-equip-casting-costs, walkthrough 2026-12-23-e9a, DECISIONS D91): equip and
// casting costs. This file: the shapes the loader judges whole, and the engine half of the {0} choice.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>E9a: the shapes judged whole, each refused by name.</summary>
public static class E9aLists
{
    private static string? S(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>`per` cards in your graveyard (Cyan): of card, zone graveyard, controller you, and optionally types.</summary>
    public static bool IsGraveyardCount(JsonElement e) => S(e, "of") == "card" && S(e, "zone") == "graveyard" && S(e, "controller") == "you"
        && e.EnumerateObject().All(p => p.Name is "of" or "zone" or "controller" or "types");
    /// <summary>Row 8: "this ability triggers only once each turn" (603.2d), on a printed "whenever a [permanent] enters" ability.</summary>
    public const string TriggerLimitRefused = "\"triggers only once each turn\" on anything but a printed \"whenever a permanent enters\" ability not implemented";
    public static bool IsLimited(JsonElement a) => S(a, "limit") == "oncePerTurn" && a.TryGetProperty("trigger", out var t) && S(t, "on") == "entersBattlefield"
        && !t.TryGetProperty("orOn", out _) && t.TryGetProperty("watcherSource", out var w) && S(w, "of") == "permanent";
    /// <summary>Row 6: a leavesGraveyard trigger is "whenever one or more [type] cards leave your graveyard", nothing else.</summary>
    public const string LeavesGraveyardRefused = "a leavesGraveyard trigger other than \"whenever one or more cards leave your graveyard\" not implemented";
    public static bool IsLeavesGraveyard(JsonElement trigger, JsonElement source) => IsGraveyardCount(source)
        && trigger.TryGetProperty("oneOrMore", out var o) && o.ValueKind == JsonValueKind.True && !trigger.TryGetProperty("orOn", out _);
    public static JsonElement WithoutZone(JsonElement e)
        => JsonSerializer.SerializeToElement(e.EnumerateObject().Where(p => p.Name != "zone").ToDictionary(p => p.Name, p => p.Value));

    /// <summary>Row 3: the static owning a granted equip gives it to permanents with the subtype Equipment.</summary>
    public static bool GrantsToEquipment(JsonElement? owner) => owner is { } o && o.TryGetProperty("affected", out var a) && a.ValueKind == JsonValueKind.Object
        && a.TryGetProperty("subtypes", out var st) && st.ValueKind == JsonValueKind.Array && st.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && x.GetString() == "Equipment");

    /// <summary>Rows 1-2: the whole `while` of each equip static, as text ("" = none).</summary>
    public static Dictionary<string, string[]> EquipWhiles => new(StringComparer.Ordinal)
    { ["equipAtInstantSpeed"] = new[] { "condition=turn,whose=you" }, ["freeFirstEquip"] = new[] { "", "condition=enduringStory", "condition=turn,whose=you" } };
    private static string Flat(string json)
    {
        if (json.Length == 0) return "";
        using var d = JsonDocument.Parse(json);
        return d.RootElement.ValueKind == JsonValueKind.Object ? string.Join(",", d.RootElement.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => p.Name + "=" + p.Value)) : "?";
    }
    public static string? WhyNotEquipStatic(string node, string players, string duration, string? whileJson, bool other)
    {
        string w = Flat(whileJson ?? "");
        if (players != "you") return $"static '{node}' for players other than you not implemented";
        if (!EquipWhiles[node].Contains(w) || duration != (w == "" ? "whileSourceRemains" : "asLongAs"))
            return $"static '{node}' {(w == "" ? "with this duration and without a while" : "with this while")} not implemented";
        return other ? $"static '{node}' takes no affected and no zone" : null;
    }

    /// <summary>Row 4: `alternativeCost: {mana: "{0}", if: {condition: "controlsCommander"}}`, nothing else.</summary>
    public const string AlternativeCostRefused = "an alternative cost other than {0} while you control a commander not implemented";
    public static bool IsFreeWithCommander(JsonElement e) => S(e, "mana") == "{0}" && e.EnumerateObject().Count() == 2
        && e.TryGetProperty("if", out var i) && S(i, "condition") == "controlsCommander" && i.EnumerateObject().Count() == 1;

    /// <summary>A counted cost amount: "" = fine whole, a text = refused, null = the older rules judge it.</summary>
    public static string? WhyNotCount(JsonElement sel, bool per, bool ofCard)
    {
        if (S(sel, "of") == "card")
            return !per ? null : !ofCard ? "a cost modifier counting graveyard cards on anything but the card's own cost not implemented"
                : IsGraveyardCount(sel) ? "" : "a cost modifier counting cards anywhere but in your graveyard not implemented";
        if (!sel.TryGetProperty("historic", out var h)) return null;
        return per ? "a cost modifier counting historic permanents one by one not implemented" : h.ValueKind != JsonValueKind.True ? "\"historic\": false not implemented" : null;
    }
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (E9a): the free equip offered again after the turn's first equip; equipAtInstantSpeed ignored.</summary>
    internal static bool TestFreeEquipEveryTime, TestNoInstantEquip;

    private static ActivatedDef WithoutCosts(ActivatedDef ab) => ab with { Costs = new AbilityCosts(ManaCost.Zero) };
    private static bool CostsNothing(ActivatedDef ab) => ab.Costs with { Mana = null } == new AbilityCosts() && (ab.Costs.Mana ?? ManaCost.Zero).IsZero;

    /// <summary>TEST-ONLY ablations (row 8): the limit is ignored; the limit is applied before the additional triggers (603.2d), not after.</summary>
    internal static bool TestTriggerLimitIgnored, TestTriggerLimitBeforeExtra;
    /// <summary>TEST-ONLY: one instruction moves several objects to one zone (one trigger group).</summary>
    internal void TestMoveTogetherTo(Zone to, params int[] ids)
    {
        OpenGroup(ExileGroupKind, State, ids.ToImmutableHashSet());
        ContinueMoves(ids.Select(id => new MoveIntent(id, to, null, "test hook", null, false, false, null)).ToImmutableArray(), new CloseGroupTail(ExileGroupKind, NoTail.Instance));
        if (Paused()) return;
        Pending = null; AutoAdvance();
    }
    /// <summary>TEST-ONLY ablation (row 6): the watchers are read after the event, not before it.</summary>
    internal static bool TestGraveyardWatchersLive;

    /// <summary>Row 6 (603.10a, 603.2c, 603.3a): "whenever one or more creature cards leave your graveyard": once per event; the watchers and
    /// the cards are read from `view`, the state before the event. "Your graveyard" = the owner's (404.2); a token is no card (108.2b).</summary>
    private void DetectGraveyardLeaves(List<ObjectMovedZoneEvent> left, GameState view)
    {
        var cards = left.Where(m => view.Objects.TryGetValue(m.OldObjectId, out var o) && !o.IsToken)
            .Select(m => (m.Seq, Id: m.OldObjectId, View: GraveyardCardView(view.Objects[m.OldObjectId]))).ToList();
        if (cards.Count == 0) return;
        foreach (var wid in view.Battlefield)
        {
            if (!view.Objects.TryGetValue(wid, out var w) || !EffectHooks.TryEffectiveDef(w, view, Cards, out var wdef) || wdef == null) continue;
            int wctl = EffectHooks.DerivedController(w, view, Cards);
            foreach (var tr in EffectHooks.EffectiveTriggers(w, view, Cards))
            {
                if (tr.Source == null || !tr.On(TriggerEvent.LeavesGraveyard)) continue;
                var hits = cards.Where(c => Selectors.Matches(tr.Source, new Candidate(CandidateKind.Card, c.Id, c.View), new SelectorContext(wid, wctl))).ToList();
                QueueWatcher(tr, wdef, wid, wctl, hits.Select(c => c.Seq).ToList(), EffectHooks.LastKnownOf(w, view, Cards), "leaves graveyard", hits.Select(c => c.Id).ToList());
            }
        }
    }

    /// <summary>A permanent <paramref name="player"/> controls with this rule static (its `while` holding), or null.</summary>
    private int? RuleStaticSource(int player, string node)
    {
        foreach (var id in State.Battlefield)
            if (State.Objects.TryGetValue(id, out var o) && Ctl(o, StoredCtl.Conditions) == player
                && EffectHooks.EffectiveRuleStatics(o, State, Cards).Any(rs => rs.Node == node)) return id;
        return null;
    }

    /// <summary>"You may pay {0} rather than pay the equip cost of the first equip ability you activate each turn" (118.9, 702.6a; INT-55:
    /// every equip activated this turn counts): the permanent that permits it, or null. Two such permanents name the same first equip.</summary>
    private int? FreeEquipSource(int player, ActivatedDef ab)
        => ab.Keyword != "equip" || CostsNothing(ab) || (State.Players[player].EquipsThisTurn > 0 && !TestFreeEquipEveryTime) ? null : RuleStaticSource(player, "freeFirstEquip");

    /// <summary>The cheapest way the player may pay: {0} instead of every printed cost when it is permitted. What the offers read.</summary>
    private ActivatedDef EasiestWay(int player, ActivatedDef ab) => FreeEquipSource(player, ab) != null ? WithoutCosts(ab) : ab;
    private static ActivatedDef AsChosen(PendingActivation a, ActivatedDef ab) => a.Alternative == "free" ? WithoutCosts(ab) : ab;

    /// <summary>Row 2 (702.6a, 602.5d, 117.1b): equip abilities any time you could cast an instant. Lifts the sorcery timing only.</summary>
    private bool EquipAtInstantSpeed(int player, ActivatedDef ab) => !TestNoInstantEquip && ab.Keyword == "equip" && RuleStaticSource(player, "equipAtInstantSpeed") != null;

    private AlternativeCostRequest? EquipChoice(PendingActivation a, CardDefinition def, ActivatedDef ab)
    {
        if (FreeEquipSource(a.Player, ab) is not int src) return null;
        bool Can(ActivatedDef way) => ab.TargetsRequired == 0 || !AbilityTargetOptions(a.SourceObjectId, def, way, a.Player).IsEmpty;
        return new AlternativeCostRequest(NextReq(), a.Player, a.SourceObjectId, a.AbilityIndex, ImmutableArray.Create(
            new AlternativeCostOption("free", ManaCost.Zero, Can(WithoutCosts(ab)), src),
            new AlternativeCostOption("printed", ab.Costs.Mana ?? ManaCost.Zero,
                WhyCannotActivate(a.Player, a.SourceObjectId, a.AbilityIndex, withSources: true, printedOnly: true) == null && Can(ab)))) { Cancelable = true };
    }

    /// <summary>Row 4 (118.9, 903.3d): this spell may be cast without paying its mana cost now (anyone's commander counts).</summary>
    private bool FreeSpell(int player, CardDefinition def) => def.FreeWithCommander && ControlsCommander(player);

    private AlternativeCostRequest? SpellChoice(int player, int cardId, CardDefinition def)
    {
        if (!FreeSpell(player, def) || (def.Cost ?? ManaCost.Zero).IsZero) return null;
        bool Can(bool free) => CastAffordable(player, def, Costs.SpellTotal(State, Cards, player, def, ImmutableArray<Target>.Empty, CommanderKeyIfInCommandZone(cardId), cardId, free), out _, out _)
            || def.NeedsTargets && Costs.TargetDependentReduction(State, Cards, player, def);
        return new AlternativeCostRequest(NextReq(), player, cardId, -1, ImmutableArray.Create(
            new AlternativeCostOption("free", ManaCost.Zero, Can(true), cardId),
            new AlternativeCostOption("printed", def.Cost ?? ManaCost.Zero, Can(false)))) { Cancelable = true, SpellObjectId = cardId };
    }

    private SubmitResult SubmitAlternativeCost(AlternativeCostRequest req, AlternativeCostResponse resp)
    {
        if (resp.OptionIndex < 0 || resp.OptionIndex >= req.Options.Length) return SubmitResult.Fail($"Option {resp.OptionIndex} is not offered.");
        var way = req.Options[resp.OptionIndex];
        if (!way.Affordable) return SubmitResult.Fail($"You can't pay the {way.Kind} cost {way.Cost} now (601.2h)."); // I15
        if (req.SpellObjectId is int card)
        {
            if (_cast is not { } c || c.HandCardId != card) return SubmitResult.Fail("No matching cast in progress (stale cost request).");
            return ChooseCastTargets(req.PlayerIndex, card, Cards.Get(c.DefinitionId), way.Kind);
        }
        if (_activation is not { } a || a.SourceObjectId != req.SourceObjectId || a.AbilityIndex != req.AbilityIndex) return SubmitResult.Fail("No matching activation in progress (stale cost request).");
        _activation = a with { Alternative = way.Kind };
        return ContinueActivationChoices();
    }
}
