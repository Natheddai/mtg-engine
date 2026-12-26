// Prepared (CR 723.1-723.4, 704.5e, 601.2i, 707.2): a creature card with a second set of characteristics, its prepare spell. While the permanent is prepared, a copy of that spell lies in
// exile and the permanent's controller may cast it; casting it unprepares the permanent. Engine 0.3.82, schema 0.49 (D119), ruling ENGINE-2026-12-26-prepared.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MtgEngine;

/// <summary>D119 (723.3a): the permanent becomes prepared, and the copy of its prepare spell (a whole object, `Copy.Id` the next object id) is created in exile, in one step.</summary>
public sealed record PreparedEvent(int Seq, int ObjectId, GameObject Copy) : GameEvent(Seq);
/// <summary>D119 (723.3b-d): the permanent is no longer prepared; the copy, if it still lies in exile, ceases to exist.</summary>
public sealed record UnpreparedEvent(int Seq, int ObjectId) : GameEvent(Seq);

/// <summary>The vocabulary of prepared, its folds and its questions. `GameObject.Prepared` holds the id of the copy, so the mark and the copy can't disagree.</summary>
internal static class Prepared
{
    internal const string Since = DslVocabulary.Batch17Since, Layout = "prepare", Suffix = "::prepare";
    internal const string Node = "becomePrepared", ShapeName = "becomePrepared", RestoreName = "exileCardThenCopy", ExiledCard = "exiledCard";
    /// <summary>The intervening if "there are N or more [types] cards in your graveyard" (603.4).</summary>
    internal const string Condition = "graveyardCount";
    internal const string ConditionRefused = "a graveyardCount selector other than {of: card, zone: graveyard, controller: you} with types or anyTypes not implemented";
    internal const string ControlsCardRefused = "controls: cards aren't controlled (109.4): a selector of cards not implemented (graveyardCount counts cards in your graveyard)";
    internal static readonly string[] Fields = { "manaCost", "name", "spell", "text", "types" };
    internal static int Minor => DslVocabulary.MinorOf(Since);

    /// <summary>TEST-ONLY ablations (PreparedTests): the copy outlives its permanent; casting it doesn't unprepare; the permanent's owner may cast it instead of its controller; the token takes
    /// the counters the card's permanent last had.</summary>
    [Flags] internal enum Ablation { None = 0, CopyOutlivesPermanent = 1, StaysPrepared = 2, OwnerMayCast = 4, TokenKeepsCounter = 8 }
    internal static Ablation TestAblation { get; set; }
    internal static bool Off(Ablation a) => (TestAblation & a) != 0;

    // ------------------------------------------------------------------ effect lists
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();
    internal static IEnumerable<AbilityShapes.Shape> Shapes()
    {
        // 723.3a: "this creature becomes prepared"
        yield return new(ShapeName, "triggered", Since, Parse("[{\"node\":\"" + Node + "\",\"target\":{\"self\":true}}]"));
        // 608.2b, 608.2c, 707.2: "exile target [type] card from [a] graveyard. Create a token that's a copy of it."
        yield return new(RestoreName, "spell", Since, Parse("[{\"node\":\"moveZone\",\"destination\":\"exile\",\"target\":\"$permanentCardInGraveyard\"},{\"node\":\"copyPermanent\",\"target\":{\"of\":\"card\",\"ref\":\"movedByPreviousEffect\"}}]"))
            { Targets = DslVocabulary.TargetCardInGraveyard };
    }

    /// <summary>Token $permanentCardInGraveyard: a chosen card in a graveyard, of one of these types; `types` holds one, `anyTypes` more ("artifact or creature").</summary>
    internal static readonly string[] CopiedTypes = { "Artifact", "Creature" };
    internal static bool IsCopiedCard(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.Object) return false;
        bool Is(string f, params string[] w) => v.TryGetProperty(f, out var x) && x.ValueKind == JsonValueKind.String && w.Contains(x.GetString(), StringComparer.Ordinal);
        bool one = v.TryGetProperty("types", out var t), any = v.TryGetProperty("anyTypes", out var a);
        return Is("of", "card") && Is("zone", "graveyard") && Is("mode", "target") && one != any && TypeList(one ? t : a, CopiedTypes, one ? 1 : 2, one ? 1 : CopiedTypes.Length)
            && v.EnumerateObject().All(p => p.Name is "of" or "zone" or "mode" or "types" or "anyTypes" || p.Name == "controller" && Is("controller", "you", "opponent"));
    }
    private static bool TypeList(JsonElement v, string[] of, int least, int most)
        => v.ValueKind == JsonValueKind.Array && v.GetArrayLength() >= least && v.GetArrayLength() <= most
            && v.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String && of.Contains(x.GetString(), StringComparer.Ordinal)) && v.EnumerateArray().Select(x => x.GetString()).Distinct().Count() == v.GetArrayLength();

    internal static ImmutableArray<AbilityEffect>? Lower(string name, JsonElement ef)
    {
        if (name == ShapeName) return ImmutableArray.Create(new AbilityEffect(CardEffect.BecomePrepared, 0, 0, "", null, null, "self"));
        if (name != RestoreName) return null;
        var gy = JsonNode.Parse(ef[0].GetProperty("target").GetRawText())!.AsObject(); gy.Remove("zone"); gy.Remove("mode");
        return ImmutableArray.Create(
            new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "card", null, null, DslVocabulary.TargetCardInGraveyard, Destination: Zone.Exile, GroupSelector: gy.ToJsonString()),
            new AbilityEffect(CardEffect.CopyPermanent, 0, 0, "", null, null, ExiledCard) { Copy = new TokenCopy() });
    }

    internal static string? Text(AbilityEffect e, string name) => e.Effect == CardEffect.BecomePrepared ? $"{name} becomes prepared" : null;

    // ------------------------------------------------------------------ the condition
    /// <summary>The one form of the condition's selector (manifest conditions.graveyardCount): cards in your graveyard of all of `types`, or of any of `anyTypes`.</summary>
    internal static bool Counts(JsonElement sel)
    {
        if (sel.ValueKind != JsonValueKind.Object) return false;
        bool Is(string f, string w) => sel.TryGetProperty(f, out var x) && x.ValueKind == JsonValueKind.String && x.GetString() == w;
        return Is("of", "card") && Is("zone", "graveyard") && Is("controller", "you") && !(sel.TryGetProperty("types", out _) && sel.TryGetProperty("anyTypes", out _))
            && sel.EnumerateObject().All(p => p.Name is "of" or "zone" or "controller" || p.Name is "types" or "anyTypes" && TypeList(p.Value, DslVocabulary.CardTypeNames.ToArray(), 1, int.MaxValue));
    }
    internal static bool OfCards(JsonElement v) => v.ValueKind == JsonValueKind.Object && v.TryGetProperty("selector", out var s) && s.ValueKind == JsonValueKind.Object
        && s.TryGetProperty("of", out var of) && of.ValueKind == JsonValueKind.String && of.GetString() == "card";

    /// <summary>"artifact and/or creature ": the kinds of card the condition counts, as printed.</summary>
    internal static string Kinds(Selector sel) => !sel.AnyTypes.IsDefaultOrEmpty ? string.Join(" and/or ", sel.AnyTypes.Select(t => t.ToLowerInvariant())) + " "
        : sel.Types.IsDefaultOrEmpty ? "" : string.Join(" ", sel.Types.Select(t => t.ToLowerInvariant())) + " ";

    // ------------------------------------------------------------------ the prepare spell in the card file
    internal static bool Has(JsonElement c) => c.TryGetProperty("layout", out var l) && l.ValueKind == JsonValueKind.String && l.GetString() == Layout;

    // ------------------------------------------------------------------ folds (I4)
    internal static GameState Apply(GameState s, PreparedEvent e)
    {
        if (e.Copy.Id != s.NextObjectId) throw new InvalidOperationException($"Prepared: copy id {e.Copy.Id} != NextObjectId {s.NextObjectId}.");
        return s with
        {
            NextObjectId = s.NextObjectId + 1, Exile = s.Exile.Add(e.Copy.Id),
            Objects = s.Objects.SetItem(e.ObjectId, s.Objects[e.ObjectId] with { Prepared = e.Copy.Id }).Add(e.Copy.Id, e.Copy),
        };
    }
    internal static GameState Apply(GameState s, UnpreparedEvent e)
    {
        var o = s.Objects[e.ObjectId];
        var objs = s.Objects.SetItem(e.ObjectId, o with { Prepared = 0 });
        bool waits = objs.TryGetValue(o.Prepared, out var copy) && copy.Zone == Zone.Exile;
        return s with { Objects = waits ? objs.Remove(o.Prepared) : objs, Exile = waits ? s.Exile.Remove(o.Prepared) : s.Exile };
    }

    /// <summary>723.3c: with the zone change of a prepared permanent its waiting copy ceases to exist (one that is being cast stays, 601.2a); with the copy's own move to the stack (601.2a) the mark follows it until the spell is cast.</summary>
    internal static void Moved(GameObject old, GameObject now, ref ImmutableDictionary<int, GameObject> objs, ref ImmutableArray<int> exile, ImmutableArray<int> battlefield)
    {
        if (old.Prepared != 0 && old.Zone == Zone.Battlefield && !Off(Ablation.CopyOutlivesPermanent) && objs.TryGetValue(old.Prepared, out var copy) && Waits(copy)) { objs = objs.Remove(old.Prepared); exile = exile.Remove(old.Prepared); }
        if (!Waits(old)) return;
        foreach (int id in battlefield) if (objs.TryGetValue(id, out var p) && p.Prepared == old.Id) { objs = objs.SetItem(id, p with { Prepared = now.Id }); return; }
    }

    // ------------------------------------------------------------------ questions
    /// <summary>A copy of a prepare spell that lies in exile, waiting to be cast.</summary>
    internal static bool Waits(GameObject o) => o.IsCopy && o.Zone == Zone.Exile;
    /// <summary>707.10, 723.3b: as the waiting copy goes to the stack it is a copy of a spell, not a token, and belongs to the player who casts it.</summary>
    internal static GameObject AsSpell(GameObject now, GameObject old, int caster) => Waits(old) && now.Zone == Zone.Stack ? now with { IsCopy = true, IsToken = false, OwnerIndex = caster } : now;
    internal static GameObject? Of(int copyId, GameState s)
    {
        foreach (int id in s.Battlefield) if (s.Objects.TryGetValue(id, out var o) && o.Prepared == copyId) return o;
        return null;
    }
}

public sealed partial class GameEngine
{
    /// <summary>723.3a: the ability's source, still that permanent, becomes prepared if it has a prepare spell now (what it copies counts, 707.2) and isn't prepared yet; the copy has that spell's
    /// characteristics only. It belongs to the permanent's owner while it waits, so it stays exactly as long as the permanent does when a player leaves (800.4a, 723.3c).</summary>
    private bool RunBecomePrepared(AbilityRun run, ReplacementTail next)
    {
        if (State.Objects.TryGetValue(run.SourceId, out var o) && o.Zone == Zone.Battlefield && o.Prepared == 0 && EffectHooks.TryEffectiveDef(o, State, Cards, out var def) && def?.PrepareId is { } spell)
            Append(new PreparedEvent(0, o.Id, new GameObject(State.NextObjectId, spell, o.OwnerIndex, o.OwnerIndex, Zone.Exile, false, 0, 0, State.TurnNumber) { IsCopy = true }));
        return RunTail(next, null);
    }

    /// <summary>TEST-ONLY (TokenKeepsCounter): the +1/+1 counters this card had when it was last on the battlefield.</summary>
    private int CountersOnceOn(int cardId)
        => _log.OfType<ObjectMovedZoneEvent>().LastOrDefault(m => m.NewObject.Id == cardId) is { } m ? CountersOnceOn(m.OldObjectId) + (m.FromZone == Zone.Battlefield ? LastKnownFromLog(m.OldObjectId)?.PlusOneCounters ?? 0 : 0) : 0;

    /// <summary>723.3b: only the player who controls the permanent now (I23) may cast its copy; read each time, nothing is granted.</summary>
    private bool MayCastPrepared(int player, int copyId)
        => Prepared.Of(copyId, State) is { } o && (Prepared.Off(Prepared.Ablation.OwnerMayCast) ? o.OwnerIndex : Ctl(o, StoredCtl.Actions)) == player;

    /// <summary>723.3b, 601.2i: the copy has become cast: its permanent is prepared no longer. A cast taken back never gets here.</summary>
    private void UnprepareCast(int stackObjectId)
    {
        if (!Cards.AnyPrepare || Prepared.Off(Prepared.Ablation.StaysPrepared)) return;
        if (Prepared.Of(stackObjectId, State) is { } o) Append(new UnpreparedEvent(0, o.Id));
    }

    /// <summary>603.4: "if there are N or more [types] cards in your graveyard". A card counts once however many of the types it has; a token is no card (108.2b).</summary>
    private bool GraveyardCountHolds(JsonElement condition, int controller)
        => controller >= 0 && Amounts.GraveyardCards(EffectHooks.ParseSelectorCached(E9aLists.WithoutZone(condition.GetProperty("selector")).GetRawText()), -1, controller, State, Cards) >= condition.GetProperty("atLeast").GetInt32();
}
