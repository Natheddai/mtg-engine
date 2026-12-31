// Sagas (0.3.81, schema v0.49, DECISIONS D118; ruling ENGINE-2026-12-25-classes-dice-sagas, row 4; CR 715, 704.5s): Summon: Yojimbo, and what its chapters say.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MtgEngine;

/// <summary>715.2: a Saga's chapters. In the card file a chapter is an ability of the kind `chapter` with its `chapters` (one number or more: "II, III") and its `effects` (manifest `v06.sagas`).
/// A Saga is judged as the ordinary card in which each chapter is a triggered ability with those effects (the manifest's template). Lowered: one triggered ability for each chapter number, which
/// nothing but lore counters sets off, and the first lore counter as an entry replacement of the card itself.</summary>
internal static class Sagas
{
    internal const string Since = DslVocabulary.Batch17Since, Kind = "chapter", Numbers = "chapters", Subtype = "Saga", Counter = "lore", Mark = "atChapter";
    private static readonly string[] Fields = { "kind", Numbers, "effects" };
    private const string Template = "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"upkeep\",\"source\":{\"controller\":\"you\",\"of\":\"any\"}},\"effects\":\"$effects\"}";
    internal const string FaceRefused = "a Saga as a face of a double-faced card not implemented";

    [Flags] internal enum Ablation { None = 0, SacrificedWhileChapterWaits = 1, TaxEndsWithSource = 2, OnlyLastChapterCounts = 4, NoChaptersSacrificed = 8, TaxOnPlaneswalkers = 16, OnlyHighestChapter = 32 }
    /// <summary>TEST-ONLY ablations (SagaTests): a Saga is sacrificed while its chapter waits or is on the stack; the attack tax ends when its Saga is gone; only the last chapter keeps the Saga;
    /// a Saga without chapter abilities gets counters and is sacrificed; the tax is also for planeswalkers; several counters at once
    /// trigger only the highest chapter.</summary>
    internal static Ablation TestAblation { get; set; }
    internal static bool Off(Ablation a) => (TestAblation & a) != 0;

    // ------------------------------------------------------------------ the card file

    private static bool Is(JsonElement a) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() == Kind;
    private static bool HasSubtype(JsonElement card) => card.TryGetProperty("subtypes", out var st) && st.ValueKind == JsonValueKind.Array && st.EnumerateArray().Any(IsSubtype);
    private static bool IsSubtype(JsonElement s) => s.ValueKind == JsonValueKind.String && SubtypeTable.Normalize(s.GetString()!) == Subtype;
    private static List<JsonElement> AbilitiesOf(JsonElement card) => card.TryGetProperty("abilities", out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().ToList() : new List<JsonElement>();
    internal static bool IsOne(JsonElement card) => card.ValueKind == JsonValueKind.Object && (HasSubtype(card) || AbilitiesOf(card).Any(Is));

    /// <summary>Null: neither a Saga nor a card with a chapter, or a file of an older version (where both are refused as before).</summary>
    internal static ClassLevels.Split? Of(JsonElement card, int minor)
    {
        if (minor < DslVocabulary.MinorOf(Since) || !IsOne(card)) return null;
        ClassLevels.Split No(string cause, string why) => new(null, null, cause, why);
        var abs = AbilitiesOf(card);
        if (!HasSubtype(card)) return No(RejectionCauses.Constraint, "a chapter belongs to a Saga (715.2)");
        if (!abs.Any(Is)) return No(RejectionCauses.Unimplemented, "a Saga without chapters not implemented");
        var judged = JsonNode.Parse(card.GetRawText())!.AsObject(); var marked = JsonNode.Parse(card.GetRawText())!.AsObject();
        judged["subtypes"] = new JsonArray(card.GetProperty("subtypes").EnumerateArray().Where(s => !IsSubtype(s)).Select(s => JsonNode.Parse(s.GetRawText())).ToArray());
        JsonArray flat = new(), lowered = new();
        int last = 0;
        foreach (var x in abs)
        {
            if (!Is(x)) { flat.Add(JsonNode.Parse(x.GetRawText())); lowered.Add(JsonNode.Parse(x.GetRawText())); continue; }
            foreach (var f in x.EnumerateObject()) if (!Fields.Contains(f.Name, StringComparer.Ordinal)) return No(RejectionCauses.Structure, $"unknown field '{f.Name}' in a chapter");
            if (!x.TryGetProperty(Numbers, out var ns) || ns.ValueKind != JsonValueKind.Array || ns.GetArrayLength() == 0) return No(RejectionCauses.Structure, "a chapter needs 'chapters', its numbers");
            if (!x.TryGetProperty("effects", out var ef) || ef.ValueKind != JsonValueKind.Array) return No(RejectionCauses.Structure, "a chapter needs 'effects'");
            var one = JsonNode.Parse(Template)!.AsObject(); one["effects"] = JsonNode.Parse(ef.GetRawText());
            flat.Add(one);
            foreach (var v in ns.EnumerateArray())
            {
                if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int n) || n != last + 1) return No(RejectionCauses.Parameter, "chapters are 1, 2, 3, ... in order, each once (715.2)");
                last = n;
                var m = one.DeepClone().AsObject(); m[Mark] = n; lowered.Add(m);
            }
        }
        judged["abilities"] = flat; marked["abilities"] = lowered;
        return new ClassLevels.Split(judged, marked);
    }

    internal static object Manifest => new Dictionary<string, object>
    {
        ["since"] = Since, ["kind"] = Kind, ["subtype"] = Subtype, ["fields"] = Fields, ["numbers"] = Numbers, ["firstChapter"] = 1, ["dfcFace"] = false, ["judgedAs"] = JsonDocument.Parse(Template).RootElement.Clone(),
    };

    // ------------------------------------------------------------------ the loader

    internal static TriggerDef Marked(JsonElement a, TriggerDef t) => a.TryGetProperty(Mark, out var v) && v.TryGetInt32(out int n) ? t with { Event = TriggerEvent.Chapter, Chapter = n, Scope = "self" } : t;

    /// <summary>715.3a: "this Saga enters with a lore counter on it": an entry replacement of the card itself, as a planeswalker's loyalty, so a token and a copy find it too.</summary>
    internal static List<ReplacementDef>? Lower(List<ReplacementDef>? replacements, List<TriggerDef>? triggers)
        => triggers?.Any(t => t.Chapter > 0) != true ? replacements : (replacements ?? new List<ReplacementDef>())
            .Append(new ReplacementDef(DslVocabulary.EntryEvent, "self", null, null, "enterWithCounters", 1, false, null, null, "indefinite") { CounterKind = Counter }).ToList();
    /// <summary>Whether this is the rule of 715.3a and not something the card says.</summary>
    internal static bool IsIntrinsic(ReplacementDef r) => r.CounterKind == Counter;

    // ------------------------------------------------------------------ what Summon: Yojimbo's chapters say (manifest `abilityShapes`, for any triggered ability)

    internal const string ExileName = "exileOpponentsArtifactEnchantmentOrTappedCreature", TaxName = "attackCostUntilYourNextTurn", UntilYourNextTurn = "untilYourNextTurn", WhoControl = "opponentsWhoControl";
    private const string Quality = "\"of\":\"permanent\",\"controller\":\"opponent\",\"anyOf\":[{\"types\":[\"Artifact\"]},{\"types\":[\"Enchantment\"]},{\"types\":[\"Creature\"],\"state\":[\"tapped\"]}]}";
    private const string Target = "{\"mode\":\"target\"," + Quality;
    internal static IEnumerable<AbilityShapes.Shape> Shapes()
    {
        yield return new AbilityShapes.Shape(ExileName, "triggered", Since, JsonDocument.Parse("[{\"node\":\"moveZone\",\"destination\":\"exile\",\"target\":" + Target + "}]").RootElement.Clone());
        yield return new AbilityShapes.Shape(TaxName, "triggered", Since, JsonDocument.Parse("[{\"node\":\"attackCost\",\"cost\":\"$mana\",\"target\":{\"controller\":\"you\",\"of\":\"player\"},\"duration\":\"" + UntilYourNextTurn + "\"}]").RootElement.Clone());
    }
    internal static ImmutableArray<AbilityEffect>? Lower(string name, JsonElement ef) => name switch
    {
        ExileName => ImmutableArray.Create(new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "permanent", null, null, "target", Destination: Zone.Exile, TargetQuality: "{" + Quality)),
        TaxName => ImmutableArray.Create(new AbilityEffect(CardEffect.TaxAttacks, 0, 0, "", "you", null, "you", Duration: UntilYourNextTurn) { AttackCost = ef[0].GetProperty("cost").GetString() }),
        _ => null,
    };
    /// <summary>The chosen target of a triggered ability of the first shape (603.3d).</summary>
    internal static string? TargetSpec(string name) => name == ExileName ? Target : null;
    internal static string? Text(AbilityEffect e) => e switch
    {
        { Effect: CardEffect.MoveZoneTo, UpToOne: false, TargetQuality: "{" + Quality } => "exile target artifact, enchantment, or tapped creature an opponent controls",
        { Effect: CardEffect.TaxAttacks } => $"until your next turn, creatures can't attack you unless their controller pays {e.AttackCost} for each of those creatures",
        _ => null,
    };

    private static readonly (int Value, string Sign)[] RomanSigns = { (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") };
    /// <summary>A chapter's number as the card prints it.</summary>
    internal static string Roman(int n)
    {
        string s = "";
        foreach (var (value, sign) in RomanSigns) for (; n >= value; n -= value) s += sign;
        return s;
    }
}

/// <summary>508.1h: what each creature that attacks a player costs its controller, until the next turn of <paramref name="UntilTurnOf"/> begins. It is about the player: what made it may be gone.</summary>
public sealed record AttackTax(string Cost, int UntilTurnOf);
/// <summary>D118: from now on creatures can't attack <paramref name="Player"/> unless their controller pays <paramref name="Cost"/> for each of them (611.2c: also creatures that come later).</summary>
public sealed record AttackTaxedEvent(int Seq, int Player, string Cost, int UntilTurnOf) : GameEvent(Seq);

public sealed partial class GameEngine
{
    /// <summary>715.2d: the number of a Saga's last chapter, from the chapter abilities it has now; null when it has none, and no rule of Sagas is then about it (Wizards 2025-06-06).</summary>
    private int? FinalChapterOf(GameObject o)
    {
        int last = 0;
        foreach (var t in EffectHooks.EffectiveTriggers(o, State, Cards)) if (t.Chapter > last) last = t.Chapter;
        if (last == 0 && Sagas.Off(Sagas.Ablation.NoChaptersSacrificed) && Cards.TryGet(o.DefinitionId, out var d)) last = d?.Triggers?.Max(t => t.Chapter) ?? 0;
        return last == 0 ? null : last;
    }

    /// <summary>505.4, 715.3c: as its precombat main phase begins, the active player puts a lore counter on each Saga with chapters they control. It doesn't use the stack; all of them are one
    /// action, so chapters are looked for after the last.</summary>
    private void PutTurnLoreCounters()
    {
        if (!Cards.AnySaga || State.Step != TurnStep.Main1) return;
        var had = State.Battlefield.Where(id => State.Objects.TryGetValue(id, out var o) && Ctl(o) == State.ActivePlayer && FinalChapterOf(o) != null).Select(id => (Id: id, Lore: LoreOn(id))).ToList();
        var puts = had.Select(h => (h.Id, h.Lore, Append(NamedCounters.Changed(State.Objects[h.Id], Sagas.Counter, Numbers.Add(h.Lore, 1))).Seq)).ToList();
        foreach (var (id, before, seq) in puts) DetectChapters(id, before, seq);
    }

    private int LoreOn(int id) => State.Objects.TryGetValue(id, out var o) ? NamedCounters.CountOf(o, Sagas.Counter) : 0;

    /// <summary>715.2b: lore counters were put on this permanent, which had <paramref name="before"/>: each of its chapters above that number, up to the number it has now, triggers. Fewer
    /// counters than before trigger nothing.</summary>
    private void DetectChapters(int id, int before, int seq)
    {
        if (!Cards.AnySaga || !State.Objects.TryGetValue(id, out var o) || o.Zone != Zone.Battlefield) return;
        int now = LoreOn(id);
        if (now <= before || !EffectHooks.TryEffectiveDef(o, State, Cards, out var def) || def == null) return;
        foreach (var t in EffectHooks.EffectiveTriggers(o, State, Cards).Where(t => t.Chapter > (Sagas.Off(Sagas.Ablation.OnlyHighestChapter) ? now - 1 : before) && t.Chapter <= now).OrderBy(t => t.Chapter).ToList())
            QueueTrigger(Ctl(o, StoredCtl.Triggers), def.Id, id, $"{def.Name} chapter {Sagas.Roman(t.Chapter)}", t.Effect, t.EffectValue, seq, EffectHooks.LastKnownOf(o, State, Cards), t.IfControls,
                delayedUntil: t.DelayedUntilStep, targetPlayer: t.TargetPlayer, requiresCommander: t.RequiresCommander, manaColor: t.ManaColor, search: t.Search, amount: t.Amount, pump: t.Pump,
                tokenId: t.TokenId, targetSpec: t.TargetSpec, optional: t.Optional, condition: t.Condition, ability: t);
    }

    /// <summary>704.5s: this Saga has as many lore counters as its last chapter's number or more, and no chapter ability of this object has triggered and not yet left the stack (one that still
    /// waits to be put there counts).</summary>
    private bool SagaIsOver(GameObject o)
    {
        if (FinalChapterOf(o) is not int last || LoreOn(o.Id) < last) return false;
        if (Sagas.Off(Sagas.Ablation.SacrificedWhileChapterWaits)) return true;
        bool Keeps(int source, int chapter) => source == o.Id && chapter > 0 && (chapter == last || !Sagas.Off(Sagas.Ablation.OnlyLastChapterCounts));
        return !State.QueuedTriggers.Any(q => Keeps(q.SourceObjectId, q.Chapter)) && !State.Stack.Any(i => Keeps(i.SourceObjectId, i.Chapter));
    }

    /// <summary>D118: "until your next turn, creatures can't attack you unless their controller pays [cost] for each of those creatures". A player who has left the game gets nothing (800.4a).</summary>
    private bool RunTaxAttacks(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        if (AliveCheck(run.Controller)) Append(new AttackTaxedEvent(0, run.Controller, e.AttackCost!, run.Controller));
        return RunTail(next, null);
    }

    /// <summary>The taxes on attacks on this player, added to what permanents ask (508.1h: each is a cost of its own, and all are paid).</summary>
    private ManaCost PlusAttackTaxes(ManaCost total, int defender, bool planeswalker)
    {
        if (State.Players[defender].AttackTaxes is not { } taxes || planeswalker && !Sagas.Off(Sagas.Ablation.TaxOnPlaneswalkers)) return total;
        if (Sagas.Off(Sagas.Ablation.TaxEndsWithSource) && !State.Battlefield.Any(id => FinalChapterOf(State.Objects[id]) != null)) return total;
        foreach (var t in taxes) total = Costs.Add(total, ManaCost.Parse(t.Cost));
        return total;
    }
}
