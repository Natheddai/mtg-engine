// Token copies (0.3.70, schema v0.45, DECISIONS D104; ruling ENGINE-2026-12-24-token-copies): Helm of the Host, Cadric, Soul Kindler.
using System;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MtgEngine;

/// <summary>"Create a token that's a copy of [Word]" in an ability's list (707.2). NotLegendary: "except the token isn't legendary", part of what is copied
/// (707.9b). Gains: "that token gains [keywords]", with no end and never part of the copy. AtNextEndStep: "sacrifice" or "exile" it at the beginning of the next end step (603.7).</summary>
public sealed record TokenCopy(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool NotLegendary = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<string>? Gains = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AtNextEndStep = null);

/// <summary>The effect as card data: `copyPermanent` in a triggered ability (manifest `abilityShapes`, names starting with copyToken or payCopyToken).</summary>
internal static class CopyTokens
{
    internal const string Since = DslVocabulary.Batch13Since, Prefix = "copyToken", PayPrefix = "payCopyToken";
    internal const string Legendary = "Legendary", Sacrifice = "sacrifice", Exile = "exile";

    /// <summary>The listed effects: with or without each of the three additions, alone or after "you may pay [mana]. If you do".</summary>
    internal static ImmutableArray<AbilityShapes.Shape> Shapes()
        => (from pay in new[] { false, true } from plain in new[] { false, true } from gains in new[] { false, true } from end in new[] { false, true }
            select new AbilityShapes.Shape((pay ? PayPrefix : Prefix) + (plain ? "NotLegendary" : "") + (gains ? "Gains" : "") + (end ? "NextEndStep" : ""), "triggered", Since,
                JsonDocument.Parse("[" + (pay ? "{\"node\":\"pay\",\"mana\":\"$mana\",\"optional\":true}," : "") + "{\"node\":\"copyPermanent\",\"target\":\"$copied\""
                    + (plain ? ",\"except\":{\"supertypes\":[\"" + Legendary + "\"]}" : "") + (gains ? ",\"gains\":\"$keywords\"" : "") + (end ? ",\"atNextEndStep\":\"$leaves\"" : "")
                    + (pay ? ",\"ifYouDid\":true" : "") + "}]").RootElement.Clone())).ToImmutableArray();

    /// <summary>Token $copied: the equipped creature, the object that set the ability off ("it"), or this permanent; the runner's word for it, or null.</summary>
    internal static string? Word(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.Object) return null;
        string? S(string f) => v.TryGetProperty(f, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;
        int n = v.EnumerateObject().Count();
        return n == 1 && v.TryGetProperty("self", out var self) && self.ValueKind == JsonValueKind.True ? "self"
            : n != 2 || S("of") != "permanent" ? null : S("relation") == "host" ? "equippedCreature" : S("ref") == "triggerObject" ? "triggerObject" : null;
    }

    internal static ImmutableArray<AbilityEffect> Lower(JsonElement effects)
    {
        var e = effects[effects.GetArrayLength() - 1];
        var copy = new AbilityEffect(CardEffect.CopyPermanent, 0, 0, "", null, null, Word(e.GetProperty("target"))!, IfYouDid: effects.GetArrayLength() > 1)
        {
            Copy = new TokenCopy(e.TryGetProperty("except", out _), e.TryGetProperty("gains", out var g) ? g.EnumerateArray().Select(k => k.GetString()!).ToImmutableArray() : null,
                e.TryGetProperty("atNextEndStep", out var l) ? l.GetString() : null),
        };
        return effects.GetArrayLength() == 1 ? ImmutableArray.Create(copy) : ImmutableArray.Create(E8bLists.PayOf(effects[0], out _)! with { Optional = true }, copy);
    }

    /// <summary>What a player reads.</summary>
    internal static string Text(AbilityEffect e, string name, Func<string, string> keyword)
    {
        var c = e.Copy!;
        return $"create a token that's a copy of {e.Word switch { "equippedCreature" => "equipped creature", "self" => name, _ => "it" }}{(c.NotLegendary ? ", except the token isn't legendary" : "")}"
            + (c.Gains is { } g ? $". That token gains {string.Join(" and ", g.Select(keyword))}" : "")
            + (c.AtNextEndStep is { } l ? $". {(l == Exile ? "Exile" : "Sacrifice")} {(c.Gains == null ? "that token" : "it")} at the beginning of the next end step" : "");
    }
}

/// <summary>704.5j: "the legend rule doesn't apply to [permanents you control]" (rule static `noLegendRule`): a permanent it is about is in no group of the check. "You" is the controller of the
/// permanent with the static (I23). The one reader.</summary>
internal static class LegendRule
{
    internal const string Node = "noLegendRule", Since = CopyTokens.Since;
    internal static readonly string[] Optional = { "anyTypes", "subtypes", "token", "types" };
    internal const string Refused = "noLegendRule: `affected` is {of: permanent, mode: each, controller: you} and any of token, types, anyTypes, subtypes; for as long as its source remains, without while or zone";

    /// <summary>The one form of `affected` (manifest `v06.legendRuleAffected`).</summary>
    internal static bool IsAffected(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.Object) return false;
        bool Is(string f, string w) => v.TryGetProperty(f, out var x) && x.ValueKind == JsonValueKind.String && x.GetString() == w;
        return Is("of", "permanent") && Is("mode", "each") && Is("controller", "you")
            && v.EnumerateObject().All(p => p.Name is "of" or "mode" or "controller" || Optional.Contains(p.Name, StringComparer.Ordinal)
                && (p.Name == "token" ? p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False : p.Value.ValueKind == JsonValueKind.Array && p.Value.GetArrayLength() > 0));
    }

    internal static bool Exempts(GameObject o, GameState state, CardDatabase cards)
    {
        if (!cards.AnyNoLegendRule || (GameEngine.TestCopyTokenAblation & GameEngine.CopyTokenAblation.TokensInLegendGroups) != 0) return false;
        Candidate? cand = null;
        foreach (var id in state.Battlefield)
            if (state.Objects.TryGetValue(id, out var src))
                foreach (var rs in EffectHooks.EffectiveRuleStatics(src, state, cards))
                    if (rs.Node == Node && Selectors.Matches(EffectHooks.ParseSelectorCached(rs.Affected!), cand ??= Amounts.PermanentCandidate(o, state, cards),
                            new SelectorContext(id, EffectHooks.DerivedController(src, state, cards)))) return true;
        return false;
    }
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (CopyTokenTests): the token gets the original's +1/+1 counters; it gets the original's haste as if haste were copied; "isn't legendary" is ignored; the
    /// "next" end step is always this turn's; the legend rule looks at tokens whatever a permanent says.</summary>
    [Flags] internal enum CopyTokenAblation { None = 0, CountersCopied = 1, HasteCopied = 2, LegendaryKept = 4, AlwaysThisTurn = 8, TokensInLegendGroups = 16 }
    internal static CopyTokenAblation TestCopyTokenAblation { get; set; }
    private static bool Cta(CopyTokenAblation a) => (TestCopyTokenAblation & a) != 0;

    /// <summary>The one way to make a token that's a copy (707.2, 707.5, 111.1): it enters with what the copied card enters with; its CopiedEvent comes before anything looks at it; then its statics and
    /// replacements, its own "enters" triggers and the others' (603.6a). Inside a trigger group the group's end looks at the enduring story.</summary>
    private int MakeTokenCopy(CopyIntent copy, int controller, bool tapped, string reason, int causeStack, int exileMark = 0, int counters = 0)
    {
        int nid = State.NextObjectId;
        var token = new GameObject(nid, copy.CopiedDefId, controller, controller, Zone.Battlefield, tapped, 0, counters, State.TurnNumber) { IsToken = true, ExileMark = exileMark };
        token = ReplacementEngine.TokenEntering(token, State, Cards, (TestEntryAblation & EntryAblation.TokenNoSelfEntries) != 0); // 0.3.38 (O-16 closed, 707.5): the copied entries
        var before = State;
        var made = (TokenCreatedEvent)Append(new TokenCreatedEvent(0, token, reason, causeStack));
        Append(new CopiedEvent(0, copy.Entry(State.NextCopyId, nid, made.Seq)));
        DetectStaticEntry(token, made.Seq);
        DetectReplacementEntry(token, made.Seq);
        CheckStory(); // E8a (702.195c); nothing inside a group
        DetectTokenEntryTriggers(State.Objects[nid], made.Seq);
        WatchCreated(made, before); // E1: after the CopiedEvent, so watchers see the copy (603.6a, 707.2)
        return nid;
    }

    /// <summary>What the ability copies, as it resolves: the permanent's copiable values now, or, once it has left, as it last existed on the battlefield (608.2h). Null: nothing to copy (111.12).</summary>
    private CopyIntent? CopiedNow(AbilityRun run, string word)
    {
        if (word == Prepared.ExiledCard) return run.Target is { } card && LastKnownFromLog(card.Id) is { } printed ? EffectHooks.CopyValues(printed.DefinitionId, null) : null; // D119 (707.2): the card, not what it last was on the battlefield
        int? id = word switch { "self" => run.SourceId, "equippedCreature" => EquippedNowOrLast(run), _ => run.TriggerObject };
        if (id is not int i) return null;
        if (State.Objects.TryGetValue(i, out var o) && o.Zone == Zone.Battlefield) return EffectHooks.CopySnapshot(o, State, null, null);
        return LastKnownFromLog(i) is { } lk ? EffectHooks.CopyValues(lk.DefinitionId, lk.Copy) : null;
    }

    /// <summary>608.2h, 301.5: the creature this is attached to as the ability resolves; once this has left, the one it was attached to as it left, wherever that is now.</summary>
    private int? EquippedNowOrLast(AbilityRun run)
        => State.Objects.TryGetValue(run.SourceId, out var s) && s.Zone == Zone.Battlefield ? EquippedCreatureNow(run) : LastKnownFromLog(run.SourceId)?.AttachedTo;

    private bool RunCopyToken(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        // A copy of an Aura would have to choose what it enters attached to (303.4f): not built, so none is made (D104).
        if (!AliveCheck(run.Controller) || CopiedNow(run, e.Word) is not { } copy || !Cards.TryGet(copy.CopiedDefId, out var def) || def == null || Auras.IsAura(def)) return RunTail(next, null);
        var how = e.Copy!;
        if (how.NotLegendary && !Cta(CopyTokenAblation.LegendaryKept)) copy = copy with { ExceptSupertypes = (copy.ExceptSupertypes ?? new()).Append(CopyTokens.Legendary).Distinct().ToList() };
        var original = (e.Word == "self" ? run.SourceId : e.Word == "equippedCreature" ? EquippedNowOrLast(run) : run.TriggerObject) is int oid && State.Objects.TryGetValue(oid, out var oo) ? oo : null; // ablations only
        int id = MakeTokenCopy(copy, run.Controller, def.EntersTapped, $"{Cards.Get(run.DefId).Name} creates a token copy", run.StackId, counters: Cta(CopyTokenAblation.CountersCopied) ? original?.PlusOneCounters ?? 0 : e.Word == Prepared.ExiledCard && Prepared.Off(Prepared.Ablation.TokenKeepsCounter) ? CountersOnceOn(run.Target!.Id) : 0);
        var gains = how.Gains ?? ImmutableArray<string>.Empty;
        if (Cta(CopyTokenAblation.HasteCopied) && original != null && HasKeyword(original, Keywords.Haste) && !gains.Contains(Keywords.Haste)) gains = gains.Add(Keywords.Haste);
        if (!gains.IsEmpty) // 611.2a: this token's, for as long as it exists; a copy of it has none (707.2)
            CreateResolutionEffect(run, new AbilityEffect(CardEffect.GrantKeyword, 0, 0, "", null, null, "target", Keyword: gains[0], Keywords: gains, Duration: "indefinite"), new Target(TargetType.Permanent, id));
        if (how.AtNextEndStep is { } leaves)
            Append(new DelayedTriggerCreatedEvent(0, new DelayedTrigger(State.NextTriggerId, run.Controller, run.DefId, run.SourceId, $"{Cards.Get(run.DefId).Name}: {leaves} {def.Name}",
                leaves == CopyTokens.Exile ? CardEffect.ExileMade : CardEffect.SacrificeMade, id, Cta(CopyTokenAblation.AlwaysThisTurn) ? State.TurnNumber : TurnOfNext(TurnStep.End), TurnStep.End,
                SourceNowOrLast(run.SourceId, run.DefId, run.Controller))));
        return RunTail(next, null);
    }

    /// <summary>603.7a-b: "the next [step]" is this turn's unless it has begun.</summary>
    private int TurnOfNext(TurnStep step)
    {
        int order = TurnStructure.AllSteps.IndexOf(State.Step), fireOrder = TurnStructure.AllSteps.IndexOf(step);
        return State.TurnNumber + (order >= 0 && fireOrder >= 0 && order >= fireOrder ? 1 : 0);
    }

    /// <summary>The delayed "sacrifice it" or "exile it": that same object (603.7c, 400.7); only its controller can sacrifice it (701.21a), anyone's can be exiled.</summary>
    private void ResolveMadeLeaves(StackItem top)
    {
        var tail = new ResolveTriggerTail(top.StackId, SpellOutcome.AbilityEffects);
        bool exile = top.Effect == CardEffect.ExileMade;
        if (!State.Objects.TryGetValue(top.EffectValue, out var o) || o.Zone != Zone.Battlefield || !exile && Ctl(o, StoredCtl.Actions) != top.ControllerIndex) { RunTail(tail, null); return; }
        MoveZone(o.Id, exile ? Zone.Exile : Zone.Graveyard, top.StackId, exile ? "exiled" : "sacrificed", tail: tail);
    }
}
