using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MtgEngine.Tests;

/// <summary>0.3.37 (batch 2 ruling 6233943, must-fix A1/A2, walkthrough §7.1): check-card's synthesized helper cards. The smoke
/// game used to equip a fixed helper (Fleeing Scout) with the first equip ability and to meet only `controls`-a-definition gates,
/// so an equip quality (702.6c) or a v0.25 `while` with a selector failed the smoke on a card the engine runs. The helpers are
/// built from the card's own data (no per-card code): an equip host that meets every equip quality on the card, and one gate
/// permanent per `controls` selector of a `while`. All colourless {2} 2/2 creatures (a basic land when the selector names a
/// basic land type), so any stocked land pays for them.</summary>
internal static class CheckCardHelpers
{
    private static readonly Dictionary<string, string> BasicOf = new(StringComparer.Ordinal)
    { ["Plains"] = "plains", ["Island"] = "island", ["Swamp"] = "swamp", ["Mountain"] = "mountain", ["Forest"] = "forest" };

    internal static string HostId(CardDefinition def) => "smoke_host__" + def.Id;
    internal static string GateId(CardDefinition def, int i) => "smoke_gate__" + def.Id + "__" + i;

    /// <summary>The equip qualities on the card (every equip ability's TargetQuality, parsed).</summary>
    internal static List<JsonElement> EquipQualities(CardDefinition def)
        => (def.Activated ?? new List<ActivatedDef>())
            .Where(a => a.Keyword == "equip" && a.Primary.TargetQuality != null)
            .Select(a => JsonDocument.Parse(a.Primary.TargetQuality!).RootElement.Clone())
            .Concat(def.AttachOnlyTo is { } only ? new[] { JsonDocument.Parse(only).RootElement.Clone() } : Array.Empty<JsonElement>()).ToList(); // D103: what it can be attached to

    /// <summary>E8a (702.195a): a card whose static waits for an enduring story gets two plain artifacts besides its own storied, legendary self.</summary>
    internal const string StoryId = "smoke_story", AttachmentId = "smoke_attachment";
    internal static bool NeedsStory(CardDefinition def) => (def.Statics ?? new List<StaticDef>()).Any(s => s.WhileCond?.Contains("enduringStory", StringComparison.Ordinal) == true)
        || (def.RuleStatics ?? new List<RuleStaticDef>()).Any(r => r.While?.Contains("enduringStory", StringComparison.Ordinal) == true);
    /// <summary>E8a row 3: a static on tokens or on enchanted or equipped permanents (probed on a hypothetical state).</summary>
    internal static bool AffectsTokensOrAttached(StaticDef s) => s.Target != null && s.Target.StartsWith("{", StringComparison.Ordinal)
        && EffectHooks.ParseSelectorCached(s.Target) is { } x && (x.Token != null || x.AttachedBy != null);

    /// <summary>The `while` selectors of the card's statics that read "you control …" (v0.25 WhileCond), in static order.</summary>
    internal static List<(StaticDef Static, JsonElement Selector)> GateSelectors(CardDefinition def)
    {
        var list = new List<(StaticDef, JsonElement)>();
        foreach (var s in def.Statics ?? new List<StaticDef>())
        {
            if (s.WhileCond == null) continue;
            var w = JsonDocument.Parse(s.WhileCond).RootElement;
            if (w.TryGetProperty("condition", out var c) && c.GetString() == "controls" && w.TryGetProperty("selector", out var sel))
                list.Add((s, sel.Clone()));
        }
        return list;
    }

    /// <summary>0.3.42 (§11, Mox Jasper): the selector of an activated ability's v0.6 `activateIf` controls gate ("activate only if
    /// you control a Dragon"), when one helper permanent meets it (no `atLeast` above 1, no opponents' count), else null.</summary>
    internal static JsonElement? ActivateGateSelector(ActivatedDef a)
    {
        if (a.IfCondV06 == null) return null;
        var c = JsonDocument.Parse(a.IfCondV06).RootElement;
        if (!c.TryGetProperty("condition", out var k) || k.GetString() != "controls" || !c.TryGetProperty("selector", out var sel)) return null;
        if (c.TryGetProperty("atLeast", out var al) && al.ValueKind == JsonValueKind.Number && al.GetInt32() > 1) return null;
        if (c.TryGetProperty("player", out var pl) && pl.ValueKind == JsonValueKind.String && pl.GetString() != "you") return null;
        if (sel.ValueKind != JsonValueKind.Object) return null;
        if (sel.TryGetProperty("controller", out var ct) && ct.ValueKind == JsonValueKind.String && ct.GetString() != "you") return null;
        return sel.Clone();
    }
    /// <summary>The synthesized helper that meets activated ability <paramref name="index"/>'s activateIf gate.</summary>
    internal static string ActivateGateId(CardDefinition def, int index) => "smoke_activate__" + def.Id + "_" + index;

    /// <summary>The basic land that meets a gate selector (types Land or none, subtypes a basic land type), else null.</summary>
    internal static string? BasicFor(JsonElement sel)
    {
        var subs = Strs(sel, "subtypes");
        var types = Strs(sel, "types");
        if (subs.Count == 1 && BasicOf.TryGetValue(subs[0], out var b) && (types.Count == 0 || types.SequenceEqual(new[] { "Land" }))) return b;
        return null;
    }

    /// <summary>Whether the equip host must be a commander (some equip quality says `commander: true`).</summary>
    internal static bool HostIsCommander(CardDefinition def)
        => EquipQualities(def).Any(q => q.TryGetProperty("commander", out var c) && c.ValueKind == JsonValueKind.True);

    /// <summary>0.3.38 (D71, §2.5): a card that may enter as a copy of a [selector] permanent gets a helper permanent that matches the
    /// selector (its types and subtypes; a {2} 2/2 creature when the selector names Creature or no type), on the battlefield first so
    /// the copy choice has something to copy.</summary>
    private const string CopiedStatic = "[{\"kind\":\"static\",\"static\":\"modifyPT\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"],\"controller\":\"you\"},\"duration\":\"whileSourceRemains\",\"power\":0,\"toughness\":0}]";
    internal static string CopyId(CardDefinition def) => "smoke_copy__" + def.Id;
    internal static Selector? CopySelector(CardDefinition def)
        => (def.Replacements ?? new List<ReplacementDef>()).FirstOrDefault(x => x.ReplacesEvent == DslVocabulary.EntryEvent && x.CopyOf != null)?.CopyOf
            ?? (def.EnchantSelector is string es && Selectors.Parse(JsonDocument.Parse(es).RootElement) is var en && !L(en.Types).Contains("Land") ? en : null); // D98: something for an Aura to enchant
    private static List<string> L(System.Collections.Immutable.ImmutableArray<string> a) => a.IsDefault ? new List<string>() : a.ToList();

    /// <summary>0.3.42 (§6): a card with a castFromGraveyard trigger gets a helper card of the target's types ({2}; never a land), which
    /// the smoke puts in the graveyard so the trigger has a legal target.</summary>
    internal static string GraveyardId(CardDefinition def) => "smoke_graveyard__" + def.Id;
    internal static List<string>? GraveyardTypes(CardDefinition def)
    {
        var t = (def.Triggers ?? new List<TriggerDef>()).FirstOrDefault(x => x.Effect == CardEffect.CastFromGraveyard && x.TargetSpec != null);
        if (t == null) return null;
        var types = Strs(JsonDocument.Parse(t.TargetSpec!).RootElement, "types").Where(x => x != "Land").ToList();
        return types.Count > 0 ? types : new List<string> { "Sorcery" };
    }

    /// <summary>0.3.42 (§8, Goldspan): a grantAbility static whose `affected` is a selector (grantAffected) gets a helper artifact
    /// creature of the selector's subtypes ({2}), which the smoke casts as the static's buddy.</summary>
    internal static string AffectedId(CardDefinition def) => "smoke_affected__" + def.Id;
    internal static List<string>? AffectedSubtypes(CardDefinition def)
    {
        var st = (def.Statics ?? new List<StaticDef>()).Where(x => x.Target != null && x.Target.StartsWith("{", StringComparison.Ordinal)).ToList();
        return st.Count == 0 ? null : st.SelectMany(x => Strs(JsonDocument.Parse(x.Target!).RootElement, "subtypes")).Distinct().ToList(); // D103: of all of them ("other Dwarves ...", "Vehicles ...")
    }

    /// <summary>0.3.38 (§7.1, K3): the helper instant the smoke casts at a card with a self becomesTarget trigger ({1}, target creature
    /// gets +1/+0 until end of turn).</summary>
    internal const string NudgeId = "smoke_nudge";
    /// <summary>The player who casts the nudge for <paramref name="def"/> (1 = the opponent, unless every self becomesTarget
    /// trigger's `by` names you), or null when it has none.</summary>
    internal static int? NudgedBy(CardDefinition def)
    {
        var bt = (def.Triggers ?? new List<TriggerDef>()).Where(t => t.Source == null && t.On(TriggerEvent.BecomesTarget)).ToList();
        if (bt.Count == 0) return null;
        return bt.All(t => t.By?.Controller == "you") ? 0 : 1;
    }

    /// <summary>0.3.52 (E6c, 115.1, 601.2c): a spell that targets a noncreature permanent kind ("destroy target artifact") needs one on the
    /// battlefield or it cannot even be cast. The helper is a plain {1} permanent of that type, cast by the opponent before the spell.</summary>
    internal static string TargetHelperId(string targetType) => "smoke_target__" + targetType;
    internal static bool NeedsTargetHelper(CardDefinition def)
        => (CheckCard.TestE6cAblation & 1) == 0 && def.TargetsRequired > 0 && def.TargetType is "artifact" or "enchantment";

    /// <summary>0.3.52 (E6c, 115.1, 602.2b): an activated ability that returns "target [type] card from your graveyard" (Skull of Orm,
    /// Protomatter Powder, Phyrexian Reclamation) needs such a card there to be activated. The helper is a {1} card of the selector's
    /// first type, which the smoke moves from its hand to the graveyard first.</summary>
    internal static string GraveyardCardId(CardDefinition def) => "smoke_gycard__" + def.Id;
    internal static string? GraveyardCardType(CardDefinition def)
    {
        if ((CheckCard.TestE6cAblation & 8) != 0) return null;
        var a = (def.Activated ?? new List<ActivatedDef>()).FirstOrDefault(x => x.Primary.Word == ZoneReturnWords.GraveyardCard && x.Primary.TargetQuality != null);
        if (a == null) return null;
        var types = Strs(JsonDocument.Parse(a.Primary.TargetQuality!).RootElement, "types");
        return types.Count > 0 ? types[0] : "Creature";
    }

    /// <summary>The helper card definitions for every card in <paramref name="defs"/> (loaded through the DSL loader, schema 0.25).</summary>
    internal static IEnumerable<CardDefinition> Build(IEnumerable<CardDefinition> defs)
    {
        var cards = new JsonArray();
        foreach (var def in defs)
            if (GraveyardCardType(def) is { } gty)
            {
                if (gty == "Creature") cards.Add(Creature(GraveyardCardId(def), new List<string>(), new List<string> { "Scout" }, new List<string>()));
                else cards.Add(new JsonObject
                {
                    ["id"] = GraveyardCardId(def), ["oracleId"] = GraveyardCardId(def), ["name"] = GraveyardCardId(def), ["manaCost"] = "{1}",
                    ["types"] = new JsonArray(JsonValue.Create(gty)), ["text"] = "check-card helper",
                });
            }
        foreach (var tt in defs.Where(NeedsTargetHelper).Select(d => d.TargetType).Distinct())
            cards.Add(new JsonObject
            {
                ["id"] = TargetHelperId(tt), ["oracleId"] = TargetHelperId(tt), ["name"] = TargetHelperId(tt), ["manaCost"] = "{1}",
                ["types"] = new JsonArray(JsonValue.Create(tt == "artifact" ? "Artifact" : "Enchantment")), ["text"] = "check-card helper",
            });
        foreach (var def in defs)
        {
            var quals = EquipQualities(def);
            if (quals.Count > 0)
            {
                var sup = quals.SelectMany(q => Strs(q, "supertypes")).Distinct().ToList();
                var subs = quals.SelectMany(q => Strs(q, "subtypes")).Distinct().ToList();
                cards.Add(Creature(HostId(def), sup, subs.Count > 0 ? subs : new List<string> { "Scout" }, new List<string>()));
            }
            int i = 0;
            foreach (var (_, sel) in GateSelectors(def))
            {
                if (BasicFor(sel) == null)
                {
                    var types = Strs(sel, "types").Where(t => t != "Creature").ToList();
                    cards.Add(Creature(GateId(def, i), Strs(sel, "supertypes"), Strs(sel, "subtypes") is { Count: > 0 } s ? s : new List<string> { "Scout" }, types));
                }
                i++;
            }
        }
        foreach (var def in defs)
            foreach (var a in def.Activated ?? new List<ActivatedDef>())
                if (ActivateGateSelector(a) is { } asel && BasicFor(asel) == null && !Strs(asel, "types").Contains("Land"))
                    cards.Add(Creature(ActivateGateId(def, a.Index), Strs(asel, "supertypes"),
                        Strs(asel, "subtypes") is { Count: > 0 } s2 ? s2 : new List<string> { "Scout" }, Strs(asel, "types").Where(t => t != "Creature").ToList()));
        foreach (var def in defs)
            if (CopySelector(def) is { } cs)
            {
                var types = L(cs.Types);
                bool creature = types.Count == 0 || types.Contains("Creature");
                var more = types.Where(t => t != "Creature").ToList();
                var subs = L(cs.Subtypes).Count > 0 ? L(cs.Subtypes) : L(cs.AnySubtypes).Take(1).ToList();
                // 0.3.65: what a card enters as a copy of has a static ability (+0/+0), so the check sees that it is copied (707.2)
                JsonObject Static(JsonObject c) { if (def.EnchantSelector == null) c["abilities"] = JsonNode.Parse(CopiedStatic); return c; }
                if (creature) cards.Add(Static(Creature(CopyId(def), L(cs.Supertypes), subs.Count > 0 ? subs : new List<string> { "Scout" }, more)));
                else cards.Add(Static(new JsonObject
                {
                    ["id"] = CopyId(def), ["oracleId"] = CopyId(def), ["name"] = CopyId(def), ["manaCost"] = "{2}",
                    ["types"] = new JsonArray(more.Select(t => (JsonNode)JsonValue.Create(t)!).ToArray()),
                    ["subtypes"] = new JsonArray(subs.Select(t => (JsonNode)JsonValue.Create(t)!).ToArray()), ["text"] = "check-card helper",
                }));
            }
        foreach (var def in defs)
            if (GraveyardTypes(def) is { } gt)
            {
                bool creature = gt.Contains("Creature");
                var more = gt.Where(t => t != "Creature").ToList();
                if (creature) cards.Add(Creature(GraveyardId(def), new List<string>(), new List<string> { "Scout" }, more));
                else cards.Add(new JsonObject
                {
                    ["id"] = GraveyardId(def), ["oracleId"] = GraveyardId(def), ["name"] = GraveyardId(def), ["manaCost"] = "{2}",
                    ["types"] = new JsonArray(more.Select(t => (JsonNode)JsonValue.Create(t)!).ToArray()), ["text"] = "check-card helper",
                });
            }
        foreach (var def in defs)
            if (AffectedSubtypes(def) is { } asubs) cards.Add(Creature(AffectedId(def), new List<string>(), asubs, new List<string> { "Artifact" }));
        if (defs.Any(d => NudgedBy(d) != null))
            cards.Add(JsonNode.Parse("{\"id\":\"" + NudgeId + "\",\"oracleId\":\"" + NudgeId + "\",\"name\":\"" + NudgeId + "\",\"manaCost\":\"{1}\",\"types\":[\"Instant\"],"
                + "\"text\":\"check-card helper\",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"pump\",\"power\":1,\"toughness\":0,\"duration\":\"untilEndOfTurn\","
                + "\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}}"));
        if (defs.Any(NeedsStory))
            cards.Add(JsonNode.Parse("{\"id\":\"" + StoryId + "\",\"oracleId\":\"" + StoryId + "\",\"name\":\"" + StoryId + "\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"text\":\"check-card helper\"}"));
        if (defs.Any(d => (d.Statics ?? new List<StaticDef>()).Any(AffectsTokensOrAttached)))
            cards.Add(JsonNode.Parse("{\"id\":\"" + AttachmentId + "\",\"oracleId\":\"" + AttachmentId + "\",\"name\":\"" + AttachmentId + "\",\"manaCost\":\"{1}\",\"types\":[\"Artifact\"],\"subtypes\":[\"Equipment\"],\"text\":\"check-card helper\"}"));
        if (cards.Count == 0) return Enumerable.Empty<CardDefinition>();
        var doc = new JsonObject { ["schemaVersion"] = "0.25", ["cards"] = cards };
        return DslLoader.LoadFromJson(doc.ToJsonString()).All;
    }

    private static JsonObject Creature(string id, List<string> supertypes, List<string> subtypes, List<string> moreTypes)
    {
        var types = new JsonArray(moreTypes.Select(t => (JsonNode)JsonValue.Create(t)!).Append(JsonValue.Create("Creature")!).ToArray());
        var c = new JsonObject
        {
            ["id"] = id, ["oracleId"] = id, ["name"] = id, ["manaCost"] = "{2}", ["types"] = types,
            ["subtypes"] = new JsonArray(subtypes.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray()),
            ["power"] = 2, ["toughness"] = 2, ["text"] = "check-card helper",
        };
        if (supertypes.Count > 0) c["supertypes"] = new JsonArray(supertypes.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray());
        return c;
    }

    private static List<string> Strs(JsonElement e, string prop)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(prop, out var a) && a.ValueKind == JsonValueKind.Array
            ? a.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList() : new List<string>();
}
