// DSL v0.6 vocabulary tables (engine 0.3.0, slice A1). Every legal v0.6 shape is a row here; the checker
// (DslV06.cs) reads these tables and nothing else, and the capabilities manifest key "v06" is these tables
// serialized (I12). Nothing in the checker switches on a literal that is not in a table.
//
// "Defined" vs "implemented": a value the v0.6 vocabulary defines but the engine cannot run yet is rejected with
// cause Unimplemented (never silently accepted, never a crash). A1 implements exactly what lowers to the
// pre-0.6 loader shapes; slices B..E turn more rows on by editing these tables.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MtgEngine;

/// <summary>Closed enum of loader rejection causes, in precedence order (lowest rank wins when a card has
/// several failures). Exported in the manifest and in check-card output; reason strings stay unexported.</summary>
public static class RejectionCauses
{
    public const string Structure = "Structure";       // shape: wrong JSON kind, unknown field, missing required field
    public const string Vocabulary = "Vocabulary";     // a value the vocabulary does not define
    public const string Position = "Position";         // a defined selector field used in a position that forbids it
    public const string Slot = "Slot";                 // a defined value in a slot/ability kind that does not take it
    public const string Parameter = "Parameter";       // a defined value with an illegal parameter (range, emptiness, format)
    public const string Constraint = "Constraint";     // a cross-slot rule (constraint grammar, spell triples, effect count)
    public const string Unimplemented = "Unimplemented"; // defined and well-formed, but the engine cannot run it yet
    public static readonly string[] All = { Structure, Vocabulary, Position, Slot, Parameter, Constraint, Unimplemented };
    public static int Rank(string cause) => Array.IndexOf(All, cause);
}

/// <summary>One field of an object, or one slot of an effect/cost/condition. Type is one of: enum, int, bool, string,
/// strlist, mana, selector, amount, condition, conditions, costs, effects, object (Fields = nested spec; null = opaque).</summary>
public sealed record FieldSpec(
    string Type,
    bool Required = false,
    string[]? Values = null,        // defined values (enum, strlist)
    string[]? Implemented = null,   // implemented subset of Values; null = all implemented
    string? Position = null,        // selector position / amount class (effect|static|trigger) / condition position
    int? Min = null,                // int minimum, amount minimum
    bool NonEmpty = false,          // strlist must be non-empty
    int? ImplLen = null,            // strlist: the only implemented length
    Dictionary<string, FieldSpec>? Fields = null,
    string? ValuesFrom = null,    // "subtypes": the value set is the v06.subtypes table (exported once)
    // Free text before 0.6: the value set is enforced only in files declaring 0.6 (lowered v0.1-v0.5 cards keep loading as
    // before, ruling 7cf8241 F2). Not exported: the compiler writes 0.6 files only.
    [property: System.Text.Json.Serialization.JsonIgnore] bool LegacyFreeText = false,
    string? Since = null,           // 0.3.2: first schema version that has this field ("0.7"); null = 0.6
    string? CreatureOnlySince = null, // E8a row 9: from this MINOR, required when the sibling `types` names Creature and refused when it does not (208.1)
    string? RequiredUnless = null,  // D2 (0.12): Required, unless this sibling field is present (createToken predefined)
    Dictionary<string, string>? ValuesSince = null, // G1 (0.14): enum values that a file must declare a later schema MINOR for
    string? AmountObjectSince = null, // 0.3.25 (v0.18): an amount slot that took integers only before this MINOR (pump power/toughness)
    Dictionary<string, string>? ImplementedSince = null, // 0.3.46 (v0.30): a defined value implemented from that MINOR (Unimplemented before it)
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? NamedSince = null, // batch 7b: also any plain counter name (NamedCounters) from this MINOR
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? OrXSince = null); // D102: an int that may be {kind: x}, exactly, from this MINOR

public sealed record SelField(string Type, string[]? Values, string[] Positions, Dictionary<string, string[]>? Sub = null, string? Since = null, // Since: E1 (0.9)
    Dictionary<string, string>? PositionsSince = null, // 0.3.28: a position this field joined at a later MINOR (Position before it)
    Dictionary<string, string>? ValuesSince = null); // 0.3.37: an enum value from a later MINOR (Vocabulary before it); type "selector"/"selectors": Sub["position"] = the nested selectors' position // 0.3.28: a position this field joined at a later MINOR (Position before it)
/// <summary>An amount kind (walkthrough 3.2). 0.3.25 (v0.18): Since = first MINOR that has the kind; SupportedSince = the MINOR from which a
/// defined kind is implemented (earlier files keep their verdict); ImplementedPositions = the amount classes it is implemented in (null =
/// all of Positions); CountFields/CountOf = the selector `of` and fields a counted kind implements (the same set a counted cost amount
/// implements, `costModifier.countFields`: one count vocabulary, D57).</summary>
public sealed record AmountKind(string EvaluatedAt, string[] Positions, bool Supported, Dictionary<string, FieldSpec>? Params = null,
    string? Since = null, string? SupportedSince = null, string[]? ImplementedPositions = null, string[]? CountFields = null, string? CountOf = null,
    Dictionary<string, string>? ImplementedPositionsSince = null); // 0.3.45 (v0.29): a position implemented from that MINOR (count in a static)
public sealed record CostKind(Dictionary<string, FieldSpec> Params, string[] ObjectScope, string[] Positions, string? Since = null); // Since: E10 (exert)
/// <param name="Since">0.3.36: first schema version with the kind (null = always).</param>
/// <param name="SupportedSince">0.3.36: positions where the kind is implemented although `Supported` is false, with the first schema
/// version (static `while` `turn`, v0.25).</param>
/// <param name="PositionsSince">0.3.36: a position legal only from a schema version (static `while` `turn`, v0.25).</param>
/// <param name="AnySelectorSince">0.3.36: `controls` takes any selector (not only a definition) in these positions from that version.</param>
public sealed record ConditionKind(Dictionary<string, FieldSpec> Params, string[] Positions, bool Supported, string? Since = null,
    Dictionary<string, string>? SupportedSince = null, Dictionary<string, string>? PositionsSince = null, Dictionary<string, string>? AnySelectorSince = null,
    Dictionary<string, string>? AtLeastSince = null); // 0.3.37: `controls` takes `atLeast` > 1 in these positions from that version
/// <param name="HostAffected">AE: true when the node is implemented with `affected: {relation:"host"}` ("equipped creature");
/// null otherwise (manifest: written only when true). Walkthrough 2026-11-20 AE §2.4/§6.2: layer 6 and 7c only.</param>
public sealed record StaticNode(string[] Allowed, string[] Required, bool AnyOf, bool? HostAffected = null, string? HostAffectedSince = null); // 0.3.36: HostAffectedSince = the MINOR from which HostAffected holds
public sealed record EffectNode(Dictionary<string, FieldSpec> Slots, string? Since = null); // Since: first schema version with the node
public sealed record AbilityKind(
    bool Supported,
    bool Passthrough,                         // body not recomposed in A1 (replacement): the pre-0.6 shape is checked by its own loader
    Dictionary<string, FieldSpec> Fields,
    string[] Effects, string[] EffectsImplemented, int MaxEffects, int ImplementedEffects,
    string[] Costs, string[] CostsImplemented, int ImplementedCosts,
    int? ImplementedCostsMax = null,          // 0.3.1: when set, any 1..max implemented costs, each kind at most once (implementedCosts is then unused)
    int? ImplementedEffectsMax = null,        // 0.3.2: when set, any 1..max effects are implemented (implementedEffects is then the minimum)
    int? MaxTargetedEffects = null,           // 0.3.2: at most this many effects may target (one target per ability in slice B)
    string? Since = null,                     // 0.3.21: first schema version that has this ability kind ("0.16"); null = 0.6
    Dictionary<string, string>? EffectsSince = null, // 0.3.26: an effect node legal in this kind from a later MINOR (Slot before it; triggered pump: 0.19)
    Dictionary<string, string>? EffectsImplementedSince = null); // 0.3.27: a legal node implemented in this kind from a later MINOR (Unimplemented before it; triggered createToken: 0.20)
public sealed record Match(string Path, string Op, JsonElement? Value = null);
/// <summary>0.3.42 (v0.28, §6): ExceptSince/Except: from that schema MINOR the constraint does not apply when every Except match holds
/// (targetModeNotOnCard: a chosen card in a graveyard, castFromGraveyard). Older files keep the constraint whole.</summary>
public sealed record Constraint(string Id, string Scope, string Kind, Match[] If, Match[] Then,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? ExceptSince = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] Match[]? Except = null);

public sealed record V06Tables(
    string[] Positions,
    Dictionary<string, SelField> SelectorFields,
    Dictionary<string, Dictionary<string, string>> Shorthands,   // position -> word -> selector JSON
    Dictionary<string, AmountKind> AmountKinds,
    Dictionary<string, CostKind> CostKinds,
    Dictionary<string, ConditionKind> ConditionKinds,
    Dictionary<string, AbilityKind> AbilityKinds,
    Dictionary<string, EffectNode> EffectNodes,
    Dictionary<string, StaticNode> StaticNodes,
    Dictionary<string, string[]> TriggerShapes,                  // trigger effect node -> legal target words
    Dictionary<string, string> KeywordExpansions,                // keyword -> template JSON ($costs = the keyword ability's costs)
    Constraint[] Constraints,
    Dictionary<string, string[]> ActivatedTargets,               // 0.3.1: non-mana activated effect node -> legal target words
    string[] UnimplementedSubtypes)                              // 0.3.6 T1: Enchantment subtypes rejected by name (walkthrough §2.3)
{
    public static readonly string[] AllPositions =
        { "target", "effectCount", "staticCount", "staticAffected", "resolutionAffected", "triggerSource", "costObject", "attachment", "conditionObject",
          "damageRecipient", // E2 (v0.10): trigger.recipient
          "landwalk", // 0.3.36 (v0.25): a landwalk's land (702.14a)
          "equipTarget", // 0.3.36 (v0.25): an equip ability's quality (702.6c), ANDed with "creature you control"
          "triggerPartner", // 0.3.36 (v0.25): blocks / becomesBlocked: the other creature ("a creature with deathtouch", INT-23)
          "triggerBy", "effectSource", "attachedBy", "anyOfMember", // 0.3.37 (v0.26): becomesTarget's `by`; damage `source`; attachedBy's and anyOf's nested selectors
          "spellSpent", "couldProduce", "abilitySource", "revealCard", "entryAffected", "copySource", "looked", "enchant", CastFree.Position }; // D100: the spell a castFree lets you cast. 0.3.64 (D98): what an Aura may enchant (702.5a). 0.3.38 (v0.27): addMana spendOnly/rider spell; couldProduce lands; optionalCost reveal card; other-scope entry `affected`; enterAsCopy `of`

    public static V06Tables Default { get; } = Build();

    // ---------------------------------------------------------------- self-consistency (startup check)
    /// <summary>Throws when the tables contradict themselves: an effect node an ability kind lists without a slot
    /// signature, an implemented value that is not defined, a shorthand that is not a valid selector at its position,
    /// a constraint path nobody can evaluate. Run once at startup and by the table self-check test.</summary>
    public void SelfCheck()
    {
        foreach (var (kname, k) in AbilityKinds)
        {
            foreach (var n in k.Effects)
                if (!EffectNodes.ContainsKey(n)) throw new InvalidOperationException($"v06 tables: abilityKinds.{kname}.effects lists '{n}' with no effect slot signature");
            foreach (var n in k.EffectsImplemented)
                if (!k.Effects.Contains(n)) throw new InvalidOperationException($"v06 tables: abilityKinds.{kname}.effectsImplemented '{n}' is not in effects");
            foreach (var c in k.Costs)
                if (!CostKinds.ContainsKey(c)) throw new InvalidOperationException($"v06 tables: abilityKinds.{kname}.costs lists '{c}' with no cost kind");
            foreach (var c in k.CostsImplemented)
                if (!k.Costs.Contains(c)) throw new InvalidOperationException($"v06 tables: abilityKinds.{kname}.costsImplemented '{c}' is not in costs");
        }
        foreach (var (nname, n) in EffectNodes)
            foreach (var (sname, s) in n.Slots)
                if (s.Type == "selector" && (s.Position == null || !Positions.Contains(s.Position)))
                    throw new InvalidOperationException($"v06 tables: effects.{nname}.slots.{sname} selector has no valid position");
        foreach (var (pos, words) in Shorthands)
        {
            if (!Positions.Contains(pos)) throw new InvalidOperationException($"v06 tables: shorthand position '{pos}' unknown");
            foreach (var (w, sel) in words)
            {
                using var d = JsonDocument.Parse(sel);
                foreach (var p in d.RootElement.EnumerateObject())
                    if (!SelectorFields.TryGetValue(p.Name, out var f) || !f.Positions.Contains(pos))
                        throw new InvalidOperationException($"v06 tables: shorthand {pos}.{w} uses field '{p.Name}' that is not legal at {pos}");
            }
        }
        foreach (var (node, slots) in ComputedAmountSlots) // 0.3.25: a computed slot is an amount slot of a known node
            foreach (var sl in slots)
                if (!EffectNodes.TryGetValue(node, out var cn) || !cn.Slots.TryGetValue(sl, out var cs) || cs.Type != "amount")
                    throw new InvalidOperationException($"v06 tables: amount.computedSlots.{node} names '{sl}', which is not an amount slot");
        foreach (var (kname, k) in KeywordExpansions) _ = JsonDocument.Parse(k);
        foreach (var (en, w) in TriggerShapes)
            if (!AbilityKinds["triggered"].EffectsImplemented.Contains(en))
                throw new InvalidOperationException($"v06 tables: triggerShapes lists '{en}' which triggered does not implement");
        foreach (var (sn, s) in StaticNodes)
            foreach (var f in s.Allowed.Concat(s.Required))
                if (!AbilityKinds["static"].Fields.ContainsKey(f)) throw new InvalidOperationException($"v06 tables: staticNodes.{sn} names param '{f}' that static does not carry");
        foreach (var c in Constraints)
            if (c.Scope is not ("card" or "ability" or "selector") || c.Kind is not ("implies" or "forbids"))
                throw new InvalidOperationException($"v06 tables: constraint '{c.Id}' has an unknown scope/kind");
    }

    // ---------------------------------------------------------------- the data
    /// <summary>Batch 7b: a counter kind: the listed values, or (from NamedSince) any other name without a rule of its own (122.1).</summary>
    private static FieldSpec Counter(string[] values, string[]? impl = null) => new("enum", true, values, impl, NamedSince: DslVocabulary.Batch7bSince);
    private static FieldSpec Enum(string[] values, bool req = false, string[]? impl = null) => new("enum", req, values, impl);
    private static FieldSpec Sel(string pos, bool req = false) => new("selector", req, Position: pos);
    private static FieldSpec Amt(string cls, bool req, int min = 1) => new("amount", req, Position: cls, Min: min);
    private static FieldSpec Int(bool req = false, int? min = null) => new("int", req, Min: min);
    /// <summary>0.3.25 (v0.18): pump's +N/+M: any integer as before, or (v0.18 files) a computed amount ("+X/+X where X is ...").</summary>
    private static FieldSpec PumpAmt => new("amount", true, Position: "effect", AmountObjectSince: "0.18");
    private static FieldSpec Str(bool req = false) => new("string", req);
    private static FieldSpec Cond(string pos) => new("condition", false, Position: pos);
    /// <summary>0.3.51 (v0.35, E6b; 608.2c): an effect's `if`: `is` (the spell's target matches `selector`, derived characteristics) or
    /// `compare` (`left` `op` `right`, two amounts read when the effect is reached). Manifest v06.effectIf.</summary>
    internal static Dictionary<string, FieldSpec> EffectIfFields => new(StringComparer.Ordinal)
    {
        ["condition"] = new("enum", true, new[] { "compare", "is" }),
        ["of"] = new("enum", false, new[] { "target" }),
        ["selector"] = new("selector", false, Position: "conditionObject"),
        ["left"] = new("amount", false, Position: "effect", Min: 0),
        ["op"] = new("enum", false, new[] { "atLeast" }),
        ["right"] = new("amount", false, Position: "effect", Min: 0),
    };
    /// <summary>0.3.36 (v0.25, 702.16a): protection's quality: `colors` (one protection per colour, 702.16g) or `quality`
    /// colorsOutsideCommanderIdentity (702.16h; Commander's Plate). Exactly one (checked by the checker).</summary>
    private static FieldSpec ProtectionFrom => new("object", Fields: new()
    {
        ["colors"] = new("strlist", Values: new[] { "B", "G", "R", "U", "W" }, NonEmpty: true),
        ["quality"] = new("enum", Values: DslVocabulary.ProtectionQualities),
    });

    private static V06Tables Build()
    {
        string[] Dest = { "battlefield", "exile", "graveyard", "hand", "libraryBottom", "libraryTop" }; // local: static field order would leave it null here
        string[] allPos = AllPositions.Except(new[] { "landwalk", "equipTarget", "triggerPartner", "triggerBy", "effectSource", "attachedBy", "anyOfMember", "spellSpent", "couldProduce", "abilitySource", "revealCard", "entryAffected", "copySource", "looked", "enchant", CastFree.Position }).ToArray(); // 0.3.36: the two v0.25 positions join only the fields listed below
        string[] WithSearch(string[] p) => p.Concat(new[] { "search" }).ToArray(); // I (v0.15): library-card fields only (DslLoader.SearchFilterFields)
        string[] notStatic = allPos.Where(p => p is not ("staticCount")).ToArray();
        // 0.3.21 (v0.16, walkthrough 2026-11-28 §6 W2): costAffected = the spell being paid for. It joins only the fields listed
        // with WithCost, never the allPos-wide ones (state, other, stats, ...).
        string[] WithCost(string[] p) => p.Concat(new[] { CostAffected }).ToArray();
        // 0.3.22 (v0.17): costTargets = an announced target of the spell or ability being paid for (a cost modifier's `targeting`).
        string[] WithTgt(string[] p) => p.Concat(new[] { CostTargets }).ToArray();
        var sel = new Dictionary<string, SelField>(StringComparer.Ordinal)
        {
            ["of"] = new("enum", new[] { "any", "card", "permanent", "player", "spell" }, WithTgt(WithCost(WithSearch(allPos)))),
            ["self"] = new("bool", null, new[] { "attachment", "costObject", "staticAffected", "target", "triggerSource", CostTargets },
                PositionsSince: new() { ["staticAffected"] = DslVocabulary.Batch1Since }), // 0.3.36: Konda's Hatamoto ("~ gets ... as long as")
            ["relation"] = new("enum", new[] { "host" }, new[] { "staticAffected", "target", "triggerSource" }), // E1: "whenever equipped creature dies"
            ["types"] = new("enumlist", DslVocabulary.CardTypeNames.Append("Planeswalker").OrderBy(s => s, StringComparer.Ordinal).ToArray(), WithTgt(WithCost(WithSearch(allPos))),
                ValuesSince: new() { ["Planeswalker"] = DslVocabulary.Batch5bSince }), // 0.3.46 (v0.30): "or planeswalker" (a damage recipient)
            ["notTypes"] = new("enumlist", DslVocabulary.CardTypeNames.OrderBy(s => s, StringComparer.Ordinal).ToArray(), WithCost(WithSearch(allPos))),
            ["subtypes"] = new("enumlist", SubtypeTable.All, WithTgt(WithCost(WithSearch(allPos)))),
            ["notSubtypes"] = new("enumlist", SubtypeTable.All, WithCost(WithSearch(allPos))),
            ["supertypes"] = new("enumlist", DslVocabulary.Supertypes, WithSearch(allPos)),
            ["controller"] = new("enum", new[] { "any", "opponent", "you" }, WithTgt(WithCost(allPos))),
            ["other"] = new("bool", null, allPos),
            // E1 (ruling 4ff86d6, schema v0.9): token = true matches tokens, false nontoken (111.1). Watcher sources only.
            // 0.3.23 (compiler report 563b1c0 finding 1): also effectCount, so a cost modifier can count tokens ("for each creature
            // token you control"); CostCountFields already listed it and Selectors reads it. The v0.17 JSON schema already allows
            // the field (schema-diff: no bump); only the legal positions grow.
            ["token"] = new("bool", null, new[] { "triggerSource", "effectCount", "staticAffected" }, PositionsSince: new() { ["staticAffected"] = DslVocabulary.Batch8aSince }, Since: "0.9"),
            // G1 (schema v0.14): "artifact or creature": at least one of these types (types = all of them). Chosen targets only.
            ["anyTypes"] = new("enumlist", DslVocabulary.CardTypeNames.Append("Planeswalker").OrderBy(s => s, StringComparer.Ordinal).ToArray(), new[] { "target", "search", CostAffected, "staticAffected" }, PositionsSince: new() { ["staticAffected"] = DslVocabulary.Batch8aSince }, Since: "0.14",
                ValuesSince: new() { ["Planeswalker"] = AuraRules.Since }), // D98: "creature or planeswalker" (Ossification)
            // I (schema v0.15): "Mountain or Plains card" (at least one of these subtypes) and a card's name (201.2). Search only.
            ["anySubtypes"] = new("enumlist", SubtypeTable.All, new[] { "search", CostAffected }, Since: "0.15"),
            // 0.3.21 (v0.16): a spell's colours, read from its mana cost (105.2, 202.2a). Cost modifiers only.
            ["colors"] = new("enumlist", new[] { "B", "G", "R", "U", "W" }, new[] { CostAffected, "target" }, Since: "0.16", PositionsSince: new() { ["target"] = DslVocabulary.Batch8bSince }),
            ["anyColors"] = new("enumlist", new[] { "B", "G", "R", "U", "W" }, new[] { CostAffected }, Since: "0.16"),
            ["notColors"] = new("enumlist", new[] { "B", "G", "R", "U", "W" }, new[] { "target" }, Since: DescribedTargets.Since), // D127 (105.2c): "nonblack"
            ["name"] = new("string", null, new[] { "search" }, Since: "0.15"),
            // 0.3.22 (v0.17): attacking creatures (506.4), for a counted cost amount ("for each attacking creature you control").
            ["attacking"] = new("bool", null, new[] { "effectCount", "target" }, Since: "0.17", PositionsSince: new() { ["target"] = DescribedGroups.Since }), // D133: a described group's
            // stats read layer-7 output: legal where the matched set is not itself an input to a layer (613.8).
            ["stats"] = new("stats", null, new[] { "anyOfMember", "attachment", "conditionObject", "effectCount", "target" }, // D113: anyOfMember, over spells: their printed power or toughness
                new() { ["inAnyOfAt"] = new[] { "spellSpent" }, ["inAnyOfStat"] = new[] { "power", "toughness" }, ["stat"] = new[] { "manaValue", "power", "toughness" }, ["op"] = new[] { "<=", "=", ">=" } },
                PositionsSince: new() { ["anyOfMember"] = GraveyardStatic.Since, ["attachment"] = DslVocabulary.TriggerTargetSince }),
            ["sharesTypeWith"] = new("enum", new[] { "commander" }, new[] { "spellSpent" }, Since: RiderEffects.Since), // D97 (205.3m, 903.3): a creature type of one of the caster's commanders
            ["sharesWithHost"] = new("enum", new[] { EquipmentRules.Color, EquipmentRules.CreatureType }, new[] { "staticAffected" }, Since: EquipmentRules.Since), // D103 (105.2, 205.3m): with the equipped creature
            ["state"] = new("enumlist", new[] { "attached", "attacking", "blocking", "tapped", "unattached", "untapped" }, notStatic,
                ValuesSince: new() { ["attacking"] = DslVocabulary.Batch4Since, ["blocking"] = DslVocabulary.Batch4Since }), // 0.3.42 (v0.28, §7): "attacking or blocking creature" (506.4; engine-read at target)
            ["zone"] = new("enum", new[] { "battlefield", "exile", "graveyard", "hand", "library", "stack" }, new[] { "conditionObject", "effectCount", "target" }),
            // 0.3.28 (v0.21): `mode` and `stats` at `attachment`: a triggered attach's chosen target (Frodo, walkthrough 2026-12-03 §B)
            ["mode"] = new("enum", new[] { "chosen", "each", "random", "target" }, new[] { "attachment", "resolutionAffected", "staticAffected", "target" },
                PositionsSince: new() { ["attachment"] = DslVocabulary.TriggerTargetSince },
                ValuesSince: new() { ["random"] = DslVocabulary.Batch3Since }), // 0.3.38 (v0.27, §5): chosen at random among the matches (not targeting)
            ["quantity"] = new("quantity", null, new[] { "resolutionAffected", "target" },
                new() { ["kind"] = new[] { "all", "exactly", "one", "upTo" } }),
            ["ref"] = new("enum", new[] { "chosenTarget", "createdByPreviousEffect", "movedByPreviousEffect", "targetController", "triggerObject", "triggerPlayer" }, new[] { "attachment", "effectSource", "target" }, // 0.3.53: + attachment // 0.3.36: chosenTarget, triggerObject (v0.6-only words)
                PositionsSince: new() { ["attachment"] = DslVocabulary.Batch7aSince, ["effectSource"] = DslVocabulary.Batch2Since }, ValuesSince: new() { ["triggerPlayer"] = DslVocabulary.Batch2Since, ["targetController"] = DslVocabulary.Batch5bSince }), // 0.3.46 (v0.30, INT-48): "its controller"  // 0.3.37: "that player"; damage `source`
            // 0.3.37 (v0.26, §3.2-3.3): "enchanted or equipped" (a permanent attached to it matches) and "creature or Vehicle" (any one).
            ["attachedBy"] = new("selector", null, new[] { "conditionObject", "target", "triggerSource", "staticAffected" }, new() { ["position"] = new[] { "attachedBy" } }, PositionsSince: new() { ["staticAffected"] = DslVocabulary.Batch8aSince }, Since: DslVocabulary.Batch2Since),
            ["anyOf"] = new("selectors", null, new[] { "conditionObject", "target", "triggerSource", "search" }, new() { ["position"] = new[] { "anyOfMember" } }, PositionsSince: new() { ["search"] = DslVocabulary.Batch8aSince }, Since: DslVocabulary.Batch2Since),
            ["keywords"] = new("enumlist", DslVocabulary.GrantableKeywords, new[] { "triggerPartner" }, Since: DslVocabulary.Batch1Since, ValuesSince: new(DslVocabulary.KeywordsSince)), // 0.3.36: "with deathtouch"
            ["definition"] = new("string", null, new[] { "conditionObject" }),
            // 0.3.36 (v0.25): "nonbasic landwalk" (702.14c, without a supertype); "Equip commander" (702.6c, 903.3).
            ["notSupertypes"] = new("enumlist", DslVocabulary.Supertypes, new[] { "landwalk", "conditionObject", "target" }, Since: DslVocabulary.Batch1Since),
            ["colorless"] = new("bool", null, new[] { "spellSpent", "anyOfMember" }, new() { ["inAnyOfAt"] = new[] { "spellSpent" } }, Since: LibraryTop.Since), // D110 (105.2c): a spell with no colours, also as a member of an `anyOf` over spells
            ["historic"] = new("bool", null, new[] { "effectCount" }, Since: DslVocabulary.Batch9aSince), // E9a (700.6)
            ["commander"] = new("bool", null, new[] { "target", "conditionObject" }, Since: DslVocabulary.Batch1Since),
            // 0.3.38 (v0.27, walkthrough 2026-12-12-batch3 §5, rule 10): keyword filters over the view's derived keywords (I21), and
            // "attacked this turn" (GameObject.AttackedTurn, set by the declaration of attackers).
            ["anyKeywords"] = new("enumlist", DslVocabulary.GrantableKeywords, new[] { "target", "triggerSource" }, Since: DslVocabulary.Batch3Since, ValuesSince: new(DslVocabulary.KeywordsSince)),
            ["notKeywords"] = new("enumlist", DslVocabulary.GrantableKeywords, new[] { "target", "triggerSource" }, Since: DslVocabulary.Batch3Since, ValuesSince: new(DslVocabulary.KeywordsSince)),
            ["attackedThisTurn"] = new("bool", null, new[] { "target" }, Since: DslVocabulary.Batch3Since),
        };
        // 0.3.36: a landwalk's land: of permanent with types, subtypes and supertypes (and their negations).
        foreach (var f in new[] { "of", "types", "notTypes", "subtypes", "notSubtypes", "supertypes" })
            sel[f] = sel[f] with { Positions = sel[f].Positions.Append("landwalk").ToArray(),
                PositionsSince = new Dictionary<string, string>(sel[f].PositionsSince ?? new()) { ["landwalk"] = DslVocabulary.Batch1Since } };
        // 0.3.36 (702.6c): an equip quality: "Equip legendary creature", "Equip Human", "Equip commander" (903.3).
        foreach (var f in new[] { "of", "types", "subtypes", "supertypes" })
            sel[f] = sel[f] with { Positions = sel[f].Positions.Append("triggerPartner").ToArray(),
                PositionsSince = new Dictionary<string, string>(sel[f].PositionsSince ?? new()) { ["triggerPartner"] = DslVocabulary.Batch1Since } };
        foreach (var f in new[] { "of", "subtypes", "supertypes", "commander" })
            sel[f] = sel[f] with { Positions = sel[f].Positions.Append("equipTarget").ToArray(),
                PositionsSince = new Dictionary<string, string>(sel[f].PositionsSince ?? new()) { ["equipTarget"] = DslVocabulary.Batch1Since } };
        // 0.3.37 (v0.26, walkthrough 2026-12-11-batch2): new positions and the fields each takes, all from v0.26.
        void JoinSince(string since, string pos, params string[] fields)
        {
            foreach (var f in fields)
                sel[f] = sel[f] with { Positions = sel[f].Positions.Append(pos).ToArray(),
                    PositionsSince = new Dictionary<string, string>(sel[f].PositionsSince ?? new()) { [pos] = since } };
        }
        void Join(string pos, params string[] fields) => JoinSince(DslVocabulary.Batch2Since, pos, fields);
        Join("triggerBy", "of", "controller");                                          // becomesTarget `by`: the spell or ability's controller
        Join("effectSource", "of");                                                     // damage `source` {of: permanent, ref: triggerObject}
        Join("attachedBy", "types", "anyTypes", "subtypes", "anySubtypes");             // the attachment's characteristics
        Join("anyOfMember", "types", "notTypes", "anyTypes", "subtypes", "notSubtypes", "anySubtypes", "supertypes"); // characteristic fields only
        Join("triggerSource", "anyTypes", "anySubtypes", "stats");                      // §3.1 (stats: LKI for leaves, live otherwise)
        JoinSince(DslVocabulary.Batch8bSince, "looked", "of", "types", "subtypes", "anySubtypes", "anyTypes", "supertypes"); // E8b: a looked-at library card
        Join("target", "anySubtypes");                                                   // a chosen target "Aura or Equipment" 
        // 0.3.38 (v0.27, walkthrough 2026-12-12-batch3): the batch 3 positions and the fields each takes.
        string b3 = DslVocabulary.Batch3Since;
        JoinSince(b3, "spellSpent", "of", "types", "anyTypes", "subtypes", "anySubtypes", "anyOf");              // §3.1: the spell the mana is spent on (601.2h)
        JoinSince(DslVocabulary.Batch13Since, "abilitySource", "of", "types", "anyTypes", "subtypes", "anySubtypes"); // D102 (106.6): the permanent whose ability the mana activates
        JoinSince(b3, "anyOfMember", "of");                                                                      // "Dwarf, Equipment or Saga spells" members may say of: spell
        JoinSince(b3, "couldProduce", "of", "types", "subtypes", "supertypes", "controller", "other");           // §3.2: the lands whose mana abilities are read (106.7)
        JoinSince(b3, "revealCard", "types", "subtypes", "anySubtypes", "supertypes");                           // §2.3: a card in hand that may be revealed
        JoinSince(b3, "entryAffected", "of", "types", "notTypes", "subtypes", "controller", "token");             // §2.4: the object as it would exist on the battlefield
        JoinSince(b3, "copySource", "of", "types", "subtypes", "supertypes", "controller", "other");             // §2.5: the permanent copied on entry (707.5)
        JoinSince(DescribedTargets.Since, "target", "token"); JoinSince(DescribedTargets.Since, "anyOfMember", DescribedTargets.MemberFields); // D127
        JoinSince(b3, "conditionObject", "anySubtypes");
        JoinSince(Prepared.Since, "conditionObject", "anyTypes"); // D119: "artifact and/or creature cards"
        JoinSince(AuraRules.Since, "enchant", "of", "types", "notTypes", "anyTypes", "subtypes", "notSubtypes", "anySubtypes", "supertypes", "notSupertypes", "controller", "anyOf"); // D98 (702.5a, 303.4a)
        JoinSince(CastFree.Since, CastFree.Position, "of", "types", "notTypes", "anyTypes", "subtypes", "anySubtypes", "colors"); // D100 (608.2g): the spell as it would be cast
        JoinSince(AuraRules.Since, "effectCount", "anyTypes"); JoinSince(AuraRules.Since, "staticCount", "anyTypes"); // D98: "each artifact and/or enchantment you control"
        JoinSince(DslVocabulary.Batch14Since, "triggerSource", "historic"); // D105 (700.6): "whenever you cast a historic spell" (castSource only)
        JoinSince(DslVocabulary.Batch4Since, "anyOfMember", "state");
        JoinSince(DslVocabulary.Batch5bSince, "damageRecipient", "anyOf");                                     // 0.3.46 (v0.30): "to a player or planeswalker" (The Reaver Cleaver)                                            // 0.3.42 (§7): "attacking or blocking" members                                                         // §3.5: "a Mountain or a Plains" (activateIf, Sunbillow Verge)

        // v0.5 target words, as selectors. The word -> selector map is the whole of the shorthand lowering.
        var shorthands = new Dictionary<string, Dictionary<string, string>>
        {
            ["target"] = new()
            {
                ["targetCreature"] = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}",
                ["triggerObject"] = "{\"of\":\"permanent\",\"ref\":\"triggerObject\"}", // 0.3.36 (v0.6-only): the object the trigger saw
                ["chosenTarget"] = "{\"of\":\"permanent\",\"ref\":\"chosenTarget\"}",   // 0.3.36 (v0.6-only): the trigger's chosen target ("that creature")
                ["triggerPlayer"] = "{\"of\":\"player\",\"ref\":\"triggerPlayer\"}",   // 0.3.37 (v0.6-only, v0.26): the trigger event's player ("that player")
                ["targetController"] = "{\"of\":\"player\",\"ref\":\"targetController\"}", // 0.3.46 (v0.6-only, v0.30, INT-48): the spell's target's controller (LKI)
                ["equippedCreature"] = "{\"of\":\"permanent\",\"relation\":\"host\"}", // 0.3.37 (v0.6-only, v0.26): a triggered addCounters on "equipped creature" 
                ["targetPermanent"] = "{\"mode\":\"target\",\"of\":\"permanent\"}", // 0.3.47 (v0.31): "destroy target permanent" (Beast Within, Argentum Armor)
                ["targetArtifact"] = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Artifact\"]}", // 0.3.47 (v0.31): Hoard-Smelter Dragon, Duergar Hedge-Mage
                ["targetEnchantment"] = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Enchantment\"]}", // 0.3.47 (v0.31): Duergar Hedge-Mage
                ["targetSpell"] = "{\"mode\":\"target\",\"of\":\"spell\"}",
                ["targetAny"] = "{\"mode\":\"target\",\"of\":\"any\"}",
                ["targetPlayer"] = "{\"mode\":\"target\",\"of\":\"player\"}",
                ["targetOpponent"] = "{\"controller\":\"opponent\",\"mode\":\"target\",\"of\":\"player\"}",
                ["you"] = "{\"controller\":\"you\",\"of\":\"player\"}",
                ["eachOpponent"] = "{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"player\"}",
                ["eachPlayer"] = "{\"mode\":\"each\",\"of\":\"player\"}",
                ["eachCreature"] = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}",
                // 0.3.2 (B2): an activated pump/grantKeyword affects "this creature" or "creatures you control" (no target).
                ["self"] = "{\"self\":true}",
                ["creaturesYouControl"] = "{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}",
                // AE (v0.6-only): equip's target (702.6a).
                ["targetCreatureYouControl"] = "{\"controller\":\"you\",\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}",
                // 0.3.49 (v0.6-only, v0.33, D84): "that card" / "those cards": what the previous effect of the list moved (400.7j).
                ["movedByPreviousEffect"] = "{\"of\":\"card\",\"ref\":\"movedByPreviousEffect\"}",
                // G1 (v0.14): Concerted Care's target; Easy Pickings' set.
                ["targetArtifactOrCreatureYouControl"] = "{\"anyTypes\":[\"Artifact\",\"Creature\"],\"controller\":\"you\",\"mode\":\"target\",\"of\":\"permanent\"}",
                // 0.3.51 (v0.6-only, v0.35, E6b): Loran's Escape's "target artifact or creature" (any controller). A special case of the target
                // selector (`of`, `anyTypes`, `controller`): spell `targets` is a word, so the word is the cheaper form (report G2).
                ["targetArtifactOrCreature"] = "{\"anyTypes\":[\"Artifact\",\"Creature\"],\"mode\":\"target\",\"of\":\"permanent\"}",
                [DslVocabulary.TargetArtifactOrEnchantment] = "{\"anyTypes\":[\"Artifact\",\"Enchantment\"],\"mode\":\"target\",\"of\":\"permanent\"}", // v0.43 (D96)
                [DslVocabulary.TargetArtifactEnchantmentOrTappedCreature] = "{\"anyOf\":[{\"types\":[\"Artifact\"]},{\"types\":[\"Enchantment\"]},{\"state\":[\"tapped\"],\"types\":[\"Creature\"]}],\"mode\":\"target\",\"of\":\"permanent\"}", // v0.46 (D108)
                [DslVocabulary.TargetCreatureYouDontControl] = "{\"controller\":\"opponent\",\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}", // v0.44 (D101): "target creature you don't control"
                ["eachCreatureOpponentsControl"] = "{\"controller\":\"opponent\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}",
            },
            ["attachment"] = new()
            {
                ["self"] = "{\"self\":true}", // AE (v0.6-only): equip attaches its own source
            },
            ["effectSource"] = new()
            {
                ["triggerObject"] = "{\"of\":\"permanent\",\"ref\":\"triggerObject\"}", // 0.3.37 (v0.26): "that creature deals ..." (Wrathful Red Dragon)
            },
            ["staticAffected"] = new()
            {
                ["equippedCreature"] = "{\"of\":\"permanent\",\"relation\":\"host\"}", // AE (v0.6-only): 301.5a; only for StaticNodes with HostAffected
                ["self"] = "{\"self\":true}", // 0.3.36 (v0.6-only): the static's own source (Konda's Hatamoto)
                ["eachCreature"] = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}",
                ["creaturesYouControl"] = "{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}",
                ["otherCreaturesYouControl"] = "{\"controller\":\"you\",\"mode\":\"each\",\"of\":\"permanent\",\"other\":true,\"types\":[\"Creature\"]}",
            },
            // E2 (v0.10): "deals combat damage to a player / an opponent / you". A permanent recipient is rejected by name.
            ["damageRecipient"] = new()
            {
                ["player"] = "{\"of\":\"player\"}",
                ["opponent"] = "{\"controller\":\"opponent\",\"of\":\"player\"}",
                ["you"] = "{\"controller\":\"you\",\"of\":\"player\"}",
            },
            ["triggerSource"] = new()
            {
                ["each"] = "{\"of\":\"any\"}",
                ["self"] = "{\"self\":true}",
                ["you"] = "{\"controller\":\"you\",\"of\":\"any\"}",
            },
        };

        var amounts = new Dictionary<string, AmountKind>
        {
            ["fixed"] = new("parse", new[] { "effect", "static", "trigger" }, true, new() { ["n"] = Int(true) }),
            // 107.3a (D96): the number chosen for {X}, times `times`, plus `plus`; from v0.43, only where XAmounts allows it.
            ["x"] = new("announce", new[] { "effect" }, false, new() { ["plus"] = Int(false, 1) with { Since = XAmounts.Since }, ["times"] = Int(false, 1) with { Since = XAmounts.Since } },
                SupportedSince: XAmounts.Since, ImplementedPositions: new[] { "effect" }),
            // 0.3.25 (v0.18, ruling 9571415): count, statOf, greatest and total are read once, when the effect is applied (608.2h), in
            // effect position only; a negative result is 0 (107.1b). Counted kinds count permanents with CostCountFields (D57).
            ["count"] = new("resolve", new[] { "effect", "static", "trigger" }, false,
                new() { ["of"] = Sel("effectCount", true), ["times"] = Int(false, 1) },
                SupportedSince: "0.18", ImplementedPositions: new[] { "effect" }, CountFields: CostCountFields, CountOf: "permanent",
                ImplementedPositionsSince: new() { ["static"] = DslVocabulary.Batch5Since }), // 0.3.45 (v0.29, 611.3a, 613.4c): a static modifyPT's count, read on every read
            // 0.3.45 (v0.29, walkthrough 2026-12-18-batch5 §2, 702.45b): the sum of the N of every instance of the keyword the affected
            // permanent has (Takeno: "+1/+1 for each point of bushido it has"), read on every read in layer 7c. Static only, bushido only.
            ["keywordValue"] = new("layer", new[] { "static" }, false,
                new() { ["keyword"] = Enum(new[] { "bushido" }, true), ["of"] = Enum(new[] { "affected" }, true) },
                Since: DslVocabulary.Batch5Since, SupportedSince: DslVocabulary.Batch5Since),
            // Batch 7b (611.3a, 613.4c), read in layer 7c on every read: counters of one kind on the static's source; permanents attached to the
            // affected creature (301.5, 303.4); the matching permanents, other than the affected creature, that share a creature type with it (205.3m).
            ["countersOn"] = new("layer", new[] { "static" }, false,
                new() { ["counter"] = Counter(new[] { "hone", "p1p1" }), ["of"] = Enum(new[] { "source" }, true), ["times"] = Int(false, 1) },
                Since: DslVocabulary.Batch7bSince, SupportedSince: DslVocabulary.Batch7bSince),
            ["attachedTo"] = new("layer", new[] { "static" }, false,
                new() { ["of"] = Sel("attachedBy", true), ["to"] = Enum(new[] { "affected" }, true), ["times"] = Int(false, 1) },
                Since: DslVocabulary.Batch7bSince, SupportedSince: DslVocabulary.Batch7bSince),
            ["sharesType"] = new("layer", new[] { "static" }, false,
                new() { ["of"] = Sel("effectCount", true), ["with"] = Enum(new[] { "affected" }, true), ["times"] = Int(false, 1) },
                Since: DslVocabulary.Batch7bSince, SupportedSince: DslVocabulary.Batch7bSince, CountFields: CostCountFields, CountOf: "permanent"),
            [Sagas.WhoControl] = new("resolve", new[] { "effect" }, false, new() { ["of"] = Sel("effectCount", true) }, // D118: "the number of opponents who control ..."
                Since: Sagas.Since, SupportedSince: Sagas.Since, ImplementedPositions: new[] { "effect" }, CountFields: CostCountFields, CountOf: "permanent"),
            ["greatest"] = new("resolve", new[] { "effect" }, false,
                new() { ["stat"] = Enum(new[] { "manaValue", "power", "toughness" }, true), ["of"] = Sel("effectCount", true) },
                Since: "0.18", SupportedSince: "0.18", ImplementedPositions: new[] { "effect" }, CountFields: CostCountFields, CountOf: "permanent"),
            ["statOf"] = new("resolve", new[] { "effect", "trigger" }, false,
                new() { ["stat"] = Enum(new[] { "manaValue", "power", "toughness" }, true), ["of"] = Enum(new[] { "source", "target", "triggerObject" }, true, new[] { "source", "target" })
                    with { ImplementedSince = new() { ["triggerObject"] = DslVocabulary.Batch5bSince } } }, // 0.3.46 (v0.30): Warstorm Surge's "its power" (608.2h, LKI)
                SupportedSince: "0.18", ImplementedPositions: new[] { "effect" }),
            // 0.3.37 (v0.26, 603.2g, 120.3): "that much": the damage the trigger event dealt (after prevention and replacement), stamped
            // when the trigger is queued. Triggered `damage.amount` on dealsDamage / isDealtDamage only (constraints eventAmount*).
            ["eventAmount"] = new("event", new[] { "effect" }, false, Since: DslVocabulary.Batch2Since, SupportedSince: DslVocabulary.Batch2Since, ImplementedPositions: new[] { "effect" }),
            // 0.3.51 (v0.35, E6b; 706.2, 608.2h): "where X is the result": the final result of the roll earlier in the same ability (one die),
            // read once when the effect using it is applied (manifest v06.diceResults.amount).
            ["destroyedThisWay"] = new("resolve", new[] { "effect" }, false, Since: DslVocabulary.Batch9bSince, SupportedSince: DslVocabulary.Batch9bSince, ImplementedPositions: new[] { "effect" }), // E9b (608.2h)
            ["diceResult"] = new("roll", new[] { "effect" }, false, Since: DslVocabulary.Batch6bSince, SupportedSince: DslVocabulary.Batch6bSince, ImplementedPositions: new[] { "effect" }),
            ["total"] = new("resolve", new[] { "effect" }, false,
                new() { ["stat"] = Enum(new[] { "manaValue", "power", "toughness" }, true), ["of"] = Sel("effectCount", true) },
                Since: "0.18", SupportedSince: "0.18", ImplementedPositions: new[] { "effect" }, CountFields: CostCountFields, CountOf: "permanent"),
        };

        var costs = new Dictionary<string, CostKind>
        {
            ["mana"] = new(new() { ["amount"] = new("mana", true) }, Array.Empty<string>(), new[] { "activated", "ward" }),
            ["tap"] = new(new(), Array.Empty<string>(), new[] { "activated" }),
            ["untap"] = new(new(), Array.Empty<string>(), new[] { "activated" }),
            ["sacrifice"] = new(new() { ["selector"] = Sel("costObject", true), ["count"] = Int(false, 1) with { Since = DslVocabulary.Batch8aSince } }, new[] { "self" }, new[] { "activated" }), // count: E8a row 5, zoneReturns.sacrificeChosen
            ["discard"] = new(new() { ["count"] = Int(false, 1), ["selector"] = Sel("costObject") }, new[] { "self" }, new[] { "activated" }),
            ["exert"] = new(new(), Array.Empty<string>(), new[] { "activated" }, DslVocabulary.Batch10Since), // E10 (701.43a): this permanent
            [LibraryDepth.ExileCost] = new(new() { ["selector"] = Sel("costObject", true) }, new[] { "self" }, new[] { "activated" }, LibraryDepth.Since), // D109: "exile this land"
            ["payLife"] = new(new() { ["amount"] = Int(true, 1) }, Array.Empty<string>(), new[] { "activated" }),
            [Planeswalkers.CostKind] = new(new() { ["amount"] = Int(true) }, Array.Empty<string>(), new[] { "activated" }, Planeswalkers.Since), // D107 (606.4): a signed number; its card and ability: manifest planeswalkers
            ["removeCounters"] = new(new() { ["kind"] = Counter(new[] { "p1p1" }), ["count"] = Int(true, 1) with { OrXSince = XAmounts.CountersSince } }, Array.Empty<string>(), new[] { "activated" }),
        };

        string[] allCond = { "activateIf", "interveningIf", "unless", "while" };
        var conds = new Dictionary<string, ConditionKind>
        {
            ["controls"] = new(new() { ["selector"] = Sel("conditionObject", true), ["atLeast"] = Int(false, 1) }, allCond, true,
                AnySelectorSince: new() { ["while"] = DslVocabulary.Batch1Since, ["interveningIf"] = DslVocabulary.Batch2Since, ["activateIf"] = DslVocabulary.Batch3Since }, // 0.3.36 (§5.3): "as long as you control a Mountain"; 0.3.37: "if you control a creature with power 4 or greater"
                AtLeastSince: new() { ["interveningIf"] = DslVocabulary.Batch2Since, ["activateIf"] = DslVocabulary.Batch3Since, ["while"] = DslVocabulary.Batch9aSince }), // 0.3.37: "if you control six or more lands"; 0.3.38: "activate only if you control five or more lands"
            ["controlsCommander"] = new(new(), allCond, true),
            ["opponents"] = new(new() { ["atLeast"] = Int(true, 1) }, allCond, false,
                SupportedSince: new() { ["activateIf"] = DslVocabulary.Batch3Since, ["unless"] = DslVocabulary.Batch3Since }), // 0.3.38 (§2.2, §3.5): living opponents now
            ["selfState"] = new(new() { ["state"] = Enum(new[] { "attached", "tapped", "unattached", "untapped" }, true) }, new[] { "activateIf", "interveningIf", "while" }, false),
            ["turn"] = new(new() { ["whose"] = Enum(new[] { "opponent", "you" }, true) }, new[] { "activateIf", "interveningIf", "while" }, false,
                SupportedSince: new() { ["while"] = DslVocabulary.Batch1Since }, PositionsSince: new() { ["while"] = DslVocabulary.Batch1Since }), // 0.3.36: statics' "during your turn" (O-33 static half)
            // 0.3.36 (v0.25, walkthrough 2026-12-11 §5.1): "as long as equipped creature is <quality>": the static's source is attached
            // and its host matches (printed/copied characteristics: no layer changes supertypes here, I21).
            ["host"] = new(new() { ["selector"] = Sel("conditionObject", true) }, new[] { "while" }, true, Since: DslVocabulary.Batch1Since),
            // E8a row 2 (702.195b): "as long as you have an enduring story": the source's controller has the designation.
            ["enduringStory"] = new(new(), new[] { "while" }, true, Since: DslVocabulary.Batch8aSince),
            [WholeStatics.EnteredThisTurn] = new(new(), new[] { "while" }, true, Since: WholeStatics.Since), // D108: "as long as this entered this turn"
            // 0.3.37 (v0.26, §6): "if it's enchanted or equipped": the ability's source is on the battlefield and matches (603.4).
            ["is"] = new(new() { ["selector"] = Sel("conditionObject", true) }, new[] { "interveningIf" }, true, Since: DslVocabulary.Batch2Since),
            // 0.3.42 (v0.28, §5; 603.4): "if it's the first combat phase of the turn" (Genji Glove).
            ["firstCombatPhase"] = new(new(), new[] { "interveningIf" }, true, Since: DslVocabulary.Batch4Since),
            // 0.3.42 (v0.28, §7; 602.5, O-33): "Activate only during the end of combat step" (Desert).
            // D119 (603.4, 723.3a): "if there are N or more [types] cards in your graveyard"; the selector's one form is in the manifest (conditionShapes)
            [Prepared.Condition] = new(new() { ["selector"] = Sel("conditionObject", true), ["atLeast"] = Int(true, 1) }, new[] { "interveningIf" }, true, Since: Prepared.Since),
            [Monarch.NoMonarch] = new(new(), new[] { "interveningIf" }, true, Since: Monarch.Since), // D112 (603.4, 726.1)
            ["step"] = new(new() { ["step"] = Enum(new[] { "endOfCombat" }, true) }, new[] { "activateIf" }, true, Since: DslVocabulary.Batch4Since),
            ["not"] = new(new() { ["of"] = Cond("nested") with { Required = true } }, allCond, false),
            ["all"] = new(new() { ["of"] = new("conditions", true, Position: "nested") }, allCond, false),
            ["any"] = new(new() { ["of"] = new("conditions", true, Position: "nested") }, allCond, false),
        };

        // --- effect nodes: slot signatures. Slot names are the pre-0.6 field names, so lowering a v0.5 effect is a
        // mechanical rewrite of the selector/amount slots and nothing else.
        var tgt = Sel("target", true);
        var nodes = new Dictionary<string, EffectNode>(StringComparer.Ordinal)
        {
            ["addCounters"] = new(new() { ["count"] = Amt("effect", true), ["kind"] = Counter(new[] { "hone", "p1p1", "poison" }, new[] { "p1p1", "hone" })
                with { ValuesSince = new() { ["hone"] = DslVocabulary.Batch2Since } }, ["target"] = tgt }), // 0.3.37: hone (122.1j), triggered only (counterKindsImplemented)
            ["addMana"] = new(new()
            {
                ["color"] = Enum(new[] { "B", "C", "G", "R", "U", "W" }, true) with { RequiredUnless = "couldProduce|combinations" }, ["target"] = tgt,
                ["amount"] = Int(false, 1) with { Since = "0.7" },                                                       // {R}{R}: color R, amount 2
                ["orColors"] = new("strlist", Values: new[] { "B", "C", "G", "R", "U", "W" }, NonEmpty: true, Since: "0.7"), // a choice among color + these
                // 0.3.38 (v0.27, §3): mana with strings attached (106.6), "could produce" (106.7), fixed combinations. `color` is
                // excused when couldProduce or combinations is present (a loosening: every v0.26 file still loads, I13).
                ["spendOnly"] = new("object", Fields: new() { ["cast"] = Sel("spellSpent", true), ["activate"] = Sel("abilitySource") with { Since = DslVocabulary.Batch13Since } }, Since: DslVocabulary.Batch3Since), // D102: or an ability of this permanent
                ["rider"] = new("object", Fields: new()
                {
                    ["spentOn"] = Sel("spellSpent", true),
                    ["grantKeyword"] = Enum(DslVocabulary.GrantableKeywords, true) with { ValuesSince = new(DslVocabulary.KeywordsSince), RequiredUnless = "effects" }, // D97: a keyword, or effects that happen as the mana is spent
                    ["duration"] = Enum(new[] { "untilEndOfTurn" }, true) with { RequiredUnless = "effects" },
                    ["effects"] = new("riderEffects", Since: RiderEffects.Since),
                }, Since: DslVocabulary.Batch3Since),
                ["couldProduce"] = Sel("couldProduce") with { Since = DslVocabulary.Batch3Since },
                ["combinations"] = new("colorCombos", Values: new[] { "B", "C", "G", "R", "U", "W" }, NonEmpty: true, Since: DslVocabulary.Batch3Since),
            }),
            ["addManaIdentity"] = new(new() { ["target"] = tgt,
                ["rider"] = new("object", Fields: new() // D97 (Path of Ancestry)
                {
                    ["spentOn"] = Sel("spellSpent", true),
                    ["grantKeyword"] = Enum(DslVocabulary.GrantableKeywords, true) with { ValuesSince = new(DslVocabulary.KeywordsSince), RequiredUnless = "effects" },
                    ["duration"] = Enum(new[] { "untilEndOfTurn" }, true) with { RequiredUnless = "effects" },
                    ["effects"] = new("riderEffects", Since: RiderEffects.Since),
                }, Since: RiderEffects.Since) }, "0.12"), // D1: "Add one mana of any color in your commander's color identity" (INT-7)
            ["attach"] = new(new() { ["attachment"] = Sel("attachment", true), ["to"] = Sel("target", true) }),
            ["copyPermanent"] = new(new()
            {
                ["target"] = tgt,
                ["except"] = new("object", Fields: new() { ["keywords"] = new("strlist", Values: DslVocabulary.GrantableKeywords, ValuesSince: new(DslVocabulary.KeywordsSince)), ["types"] = new("strlist", Values: DslVocabulary.CardTypeNames.OrderBy(s => s, StringComparer.Ordinal).ToArray(), LegacyFreeText: true) }),
                ["plusCounters"] = new("object", Fields: new() { ["kind"] = Enum(new[] { "p1p1" }, true), ["count"] = Int(true, 1) }),
            }),
            ["copySpell"] = new(new() { ["newTargets"] = Enum(DslVocabulary.CopyNewTargets.OrderBy(s => s, StringComparer.Ordinal).ToArray()), ["target"] = tgt }),
            ["chooseSource"] = new(new() { ["target"] = tgt }, DslVocabulary.Batch4Since), // 0.3.42 (609.7a): Opal-Eye, activated, self
            ["counter"] = new(new() { ["target"] = tgt }),
            ["createToken"] = new(new()
            {
                // 0.3.27 (v0.20, 111.3): the token's own abilities, the same list a card has (D59)
                ["abilities"] = new("abilities", Since: DslVocabulary.TokenAbilitiesSince),
                ["colors"] = new("strlist", Values: new[] { "B", "G", "R", "U", "W" }, Since: "0.12"),  // D2 (R-2): [] = colorless
                ["count"] = Amt("effect", false),
                ["keywords"] = new("strlist", Values: DslVocabulary.GrantableKeywords, ValuesSince: new(DslVocabulary.KeywordsSince)),
                ["name"] = Str(true) with { RequiredUnless = "predefined" },
                ["power"] = Int(true) with { RequiredUnless = "predefined", CreatureOnlySince = DslVocabulary.Batch8aSince },
                ["predefined"] = Enum(new[] { "Treasure" }) with { Since = "0.12" },                           // D2: CR 111.10a
                ["tapped"] = new("bool", Since: DslVocabulary.Batch6a2Since),                                 // 0.3.48 (v0.32): "create a tapped token"
                ["subtypes"] = new("strlist", ValuesFrom: "subtypes"),
                ["target"] = tgt,
                ["toughness"] = Int(true) with { RequiredUnless = "predefined", CreatureOnlySince = DslVocabulary.Batch8aSince },
                ["types"] = new("strlist", true, DslVocabulary.CardTypeNames.OrderBy(s => s, StringComparer.Ordinal).ToArray(), new[] { "Creature" }, NonEmpty: true, ImplLen: 1, RequiredUnless: "predefined", ImplementedSince: new() { ["Artifact"] = DslVocabulary.Batch8aSince }),
            }),
            ["damage"] = new(new() { ["amount"] = Amt("effect", true), ["target"] = tgt,
                ["source"] = Sel("effectSource") with { Since = DslVocabulary.Batch2Since } }), // 0.3.37: "that creature deals" (triggered only)
            ["destroy"] = new(new() { ["target"] = tgt }),
            // 0.3.42 (v0.28, §3, D78; 509.1c): "[you may have] target creature block it this turn if able" (Grappling Hook): the
            // chosen blocker is `target`, the attacker the trigger object ({of: permanent, ref: triggerObject}); triggered only.
            ["mustBlock"] = new(new() { ["target"] = tgt, ["attacker"] = Sel("effectSource", true), ["duration"] = Enum(new[] { "untilEndOfTurn" }) }, DslVocabulary.Batch4Since),
            // 0.3.42 (v0.28, §5; 701.26b, 500.8): Genji Glove's "untap it" (the trigger object) and "after this phase, there is an
            // additional combat phase"; triggered only.
            ["untap"] = new(new() { ["target"] = tgt }, DslVocabulary.Batch4Since),
            ["additionalCombatPhase"] = new(new(), DslVocabulary.Batch4Since),
            // 0.3.42 (v0.28, §10; 603.12): a reflexive triggered ability created as this ability resolves ("When one or more Equipment become
            // attached to that creature this way, ..."): `when` what happened this way, `ability` its effects. Implemented only as the second
            // effect of the attach-then-reflexive shape (manifest attachThenReflexive).
            ["reflexive"] = new(new() { ["when"] = new("object", true), ["ability"] = new("object", true) }, DslVocabulary.Batch4Since),
            // 0.3.42 (v0.28, §9; 702.116a): myriad's expansion: "for each opponent other than defending player, you may create a token
            // that's a copy of that creature, tapped and attacking that player; exile the tokens at end of combat". Triggered (attacks) only.
            ["attackingCopies"] = new(new() { ["for"] = Enum(new[] { "otherOpponents" }, true), ["exileAtEndOfCombat"] = new("bool", true) }, DslVocabulary.Batch4Since),
            // 0.3.42 (v0.28, §6; 601.3): "you may cast target enchantment card from your graveyard this turn" (Norika): `target` a
            // card in your graveyard (manifest triggerTarget.graveyardCard), cast only, until end of turn; triggered only.
            ["castFromGraveyard"] = new(new() { ["target"] = tgt, ["duration"] = Enum(new[] { "untilEndOfTurn" }, true) }, DslVocabulary.Batch4Since),
            // 0.3.42 (v0.28, §4; 101.2): "Your opponents can't cast spells this turn" (Silence); spell only, no target.
            ["cantCast"] = new(new() { ["players"] = Enum(new[] { "opponents" }, true), ["duration"] = Enum(new[] { "untilEndOfTurn" }, true) }, DslVocabulary.Batch4Since),
            ["sacrifice"] = new(new() { ["target"] = tgt }, DslVocabulary.TokenAbilitiesSince), // 0.3.27 (701.21a): "sacrifice it"; triggered, self only
            ["transform"] = new(new() { ["target"] = tgt }, DslVocabulary.Batch3Since), // 0.3.38 (v0.27, §4; 701.27a): "transform ~"; triggered, self only
            ["destroyAll"] = new(new() { ["target"] = tgt }),
            ["draw"] = new(new() { ["count"] = Amt("effect", true), ["target"] = tgt }),
            // 0.3.48 (v0.32, D83; 701.9a-b): "discard N cards" (the player chooses; effect lists only, v06.effectLists).
            ["discard"] = new(new() { ["count"] = Int(false, 1), ["target"] = tgt }, DslVocabulary.Batch6a2Since),
            // 0.3.50 (v0.34; 701.22a): "scry N" (the player word "you"; effect lists of spells and triggered abilities, and a triggered
            // ability's one effect). 701.22c (several players at once) is refused by name.
            ["scry"] = new(new() { ["count"] = Amt("effect", true), ["target"] = tgt }, DslVocabulary.Batch6a4Since),
            // D99 (701.18b): "exile the top N cards of your library", and how long you may play them; `delayed`: a delayed ability on those cards.
            ["exileTop"] = new(new() { ["count"] = Amt("effect", true), ["play"] = Enum(PlayFromExile.Durations), ["target"] = tgt }, PlayFromExile.Since),
            // D100 (608.2g, 118.9): "you may cast a [filter] spell from your hand with mana value N or less without paying its mana cost" (CastFree).
            [CastFree.Node] = new(new() { ["from"] = Enum(CastFree.From, true), ["filter"] = Sel(CastFree.Position), ["manaValue"] = Amt("effect", false, 0), ["compare"] = Enum(CastFree.Compares), ["target"] = tgt }, CastFree.Since),
            [PlayFromExile.DelayedNode] = new(new() { ["at"] = Enum(new[] { PlayFromExile.At }, true), ["ability"] = new("object", true) }, PlayFromExile.Since),
            // E8a row 8 (305.2): "you may play N additional lands this turn" (Explore); spell effect lists only (v06.effectLists).
            ["proliferate"] = new(new(), DslVocabulary.Batch9bSince), // E9b (701.34a): no parameters
            ["additionalLand"] = new(new() { ["count"] = Int(true, 1), ["target"] = tgt }, DslVocabulary.Batch8aSince),
            ["enterTapped"] = new(new()),
            ["enterWithCounters"] = new(new() { ["count"] = Amt("effect", true), ["kind"] = Enum(new[] { "p1p1" }, true) }),
            ["gainLife"] = new(new() { ["amount"] = Amt("effect", true), ["target"] = tgt }),
            ["loseLife"] = new(new() { ["amount"] = Amt("effect", true), ["target"] = tgt }),
            // 0.3.49 (v0.33, D84; 110.2a, 610.3, 603.7): `under` (the battlefield return's controller: you, or the card's owner),
            // `until` ("until ~ leaves the battlefield", 610.3) and `delayUntil` ("at the beginning of the next end step", 603.7a).
            ["moveZone"] = new(new() { ["destination"] = Enum(Dest, true), ["target"] = tgt,
                ["under"] = Enum(ZoneReturnUnder) with { Since = DslVocabulary.Batch6a3Since },
                ["until"] = Enum(ZoneReturnUntil) with { Since = DslVocabulary.Batch6a3Since },
                ["delayUntil"] = Enum(ZoneReturnDelay) with { Since = DslVocabulary.Batch6a3Since } }),
            ["preventDamage"] = new(new() { ["amount"] = Amt("effect", true), ["target"] = tgt }),
            ["skip"] = new(new()),
            // 0.3.30 (schema v0.23, CR 706): "roll N dS" (count dice of `sides` sides, one instruction); the roller is the ability's controller.
            ["rollDice"] = new(new() { ["count"] = Int(false, 1), ["sides"] = Int(true, 2), ["target"] = tgt,
                // 0.3.51 (v0.35, E6b, D86; 706.3a-b): a results table: rows {min, max (absent: "N+"), effects}; the row holding the result
                // runs as part of the same ability, right after the roll (manifest v06.diceResults).
                ["results"] = new("results", Since: DslVocabulary.Batch6bSince, Fields: new()
                    { ["min"] = Int(true, 1), ["max"] = Int(false, 1), ["effects"] = new("effects", true) }) }, DslVocabulary.DiceSince),
            // 0.3.2 (schema v0.7): resolution-created continuous effects of activated abilities (611.2c locked set, 613.7b).
            ["gainControl"] = new(new() { ["duration"] = Enum(new[] { "indefinite", "untilEndOfTurn" }), ["target"] = tgt }, "0.7"),
            // E8b (608.2d; 105.4, 205.3m): "choose a color" / "choose a creature type" as the effect is reached (effect lists only).
            // E8b (701.20e): "look at the top N cards of your library. You may reveal a [filter] card from among them and put it into your hand", and the rest.
            ["lookTop"] = new(new() { ["count"] = Int(true, 1), ["rest"] = Enum(E8bLists.LookRests, true),
                ["take"] = new("object", true, Fields: new() { ["filter"] = Sel("looked", true), ["upTo"] = Int(true, 1) }) }, DslVocabulary.Batch8bSince),
            // E8b (118.12, 608.2d): "you may pay {2}" as the ability resolves (`optional`); "if you do" is a later `ifYouDid`.
            ["pay"] = new(new() { ["mana"] = new("mana", true) }, DslVocabulary.Batch8bSince),
            ["choose"] = new(new() { ["choice"] = Enum(DslVocabulary.EntryChooseKinds, true) }, DslVocabulary.Batch8bSince),
            ["grantKeyword"] = new(new() { ["duration"] = Enum(new[] { "indefinite", "untilEndOfTurn" }),
                ["from"] = new("object", Since: DslVocabulary.Batch8bSince, Fields: new() { ["colors"] = new("chosenColors", true, Values: new[] { "B", "G", "R", "U", "W" }) }), // E8b (702.16a): protection from the chosen colour
                ["keyword"] = Enum(DslVocabulary.GrantableKeywords.Append("protection").OrderBy(k => k, StringComparer.Ordinal).ToArray(), true) with { RequiredUnless = "keywords",
                    ValuesSince = new(DslVocabulary.KeywordsSince) { ["protection"] = DslVocabulary.Batch8bSince } },
                ["keywords"] = new("strlist", Values: DslVocabulary.GrantableKeywords, NonEmpty: true, Since: "0.14", ValuesSince: new(DslVocabulary.KeywordsSince)), // G1: "gains hexproof and indestructible"
                ["target"] = tgt }, "0.7"),
            ["pump"] = new(new() { ["duration"] = Enum(new[] { "indefinite", "untilEndOfTurn" }), ["power"] = PumpAmt, ["target"] = tgt, ["toughness"] = PumpAmt }, "0.7"),
            // Batch 7b (113.10b, 611.2c, 514.2): "[group] lose hexproof and indestructible until end of turn"; the group is read once, on resolution.
            ["removeKeyword"] = new(new() { ["duration"] = Enum(new[] { "untilEndOfTurn" }, true),
                ["keywords"] = new("strlist", true, Values: DslVocabulary.GrantableKeywords, NonEmpty: true, ValuesSince: new(DslVocabulary.KeywordsSince)),
                ["target"] = tgt }, DslVocabulary.Batch7bSince),
            ["unattach"] = new(new() { ["attachment"] = Sel("attachment", true) }),
            ["tap"] = new(new() { ["target"] = tgt }, DslVocabulary.Batch1Since), // 0.3.36 (701.26a): activated, target creature
            // I (schema v0.15, CR 701.23/701.24): search your library. Exactly one of destination (every found card) or
            // destinations (one per card, in order: Cultivate). libraryTop goes with shuffle beforePlacing (701.24b).
            ["search"] = new(new()
            {
                ["anyNumber"] = new("bool"),
                ["count"] = Int(false, 1),
                ["destination"] = Enum(DslLoader.SearchDestinations),
                ["destinations"] = new("strlist", Values: DslLoader.SearchDestinations, NonEmpty: true),
                ["filter"] = Sel("search", true),
                ["library"] = Enum(new[] { DslVocabulary.ExiledControllers, "targetController", "you" }) with { ValuesSince = new() { ["targetController"] = DslVocabulary.Batch7aSince, [DslVocabulary.ExiledControllers] = DslVocabulary.Batch12Since } }, // 0.3.53: "its controller may search their library"
                ["reveal"] = new("bool"),
                ["shuffle"] = Enum(DslLoader.SearchShuffles, true),
                ["upTo"] = new("bool"),
            }, "0.15"),
        };
        // 0.3.29 (v0.22, 603.5, 608.2c-d): every effect node takes the flags `optional` ("you may") and `ifYouDid` ("if you do");
        // which ability kinds implement them is `OptionalKinds` (manifest `optionalEffects`).
        foreach (var n in nodes.Values)
        {
            n.Slots["optional"] = new("bool", Since: DslVocabulary.OptionalSince);
            n.Slots["ifYouDid"] = new("bool", Since: DslVocabulary.OptionalSince);
            n.Slots["ifYouDidNot"] = new("bool", Since: DslVocabulary.Batch5bSince); // 0.3.46 (v0.30, INT-49; 608.2c, 118.12): "if you don't"
            // 0.3.51 (v0.35, E6b; 608.2c): "if it's an artifact creature, ..." / "then if it has the greatest power ...": the effect happens
            // only if the condition holds when the effect is reached (manifest v06.effectIf).
            n.Slots["if"] = new("object", Since: DslVocabulary.Batch6bSince, Fields: EffectIfFields);
        }

        string[] spellDefined = { "castFree", "exileTop", "additionalLand", "choose", "untap", "discard", "scry", "addCounters", "attach", "cantCast", "copyPermanent", "copySpell", "counter", "createToken", "damage", "destroy", "destroyAll", "draw", "gainLife", "grantKeyword", "loseLife", "moveZone", "pump", "rollDice", "search", "unattach" }; // 0.3.35: pump
        string[] trigDefined = { "delayed", "castFree", "exileTop", "pay", "choose", "lookTop", "tap", "discard", "scry", "moveZone", "addCounters", "addMana", "attach", "createToken", "damage", "destroy", "draw", "gainLife", "grantKeyword", "loseLife", "mustBlock", "pump", "rollDice", "sacrifice", "search", "transform", "unattach", "untap", "additionalCombatPhase", "castFromGraveyard", "attackingCopies", "reflexive" }; // 0.3.42: reflexive (only as attachThenReflexive), mustBlock, untap, additionalCombatPhase, castFromGraveyard, attackingCopies // 0.3.36: destroy, grantKeyword // G1: addMana; I: search; 0.3.26: pump; 0.3.27: sacrifice; 0.3.38: transform
        string[] actDefined = { "castFree", "exileTop", "proliferate", "createToken", "moveZone", "addCounters", "addMana", "addManaIdentity", "attach", "chooseSource", "damage", "destroy", "draw", "gainControl", "gainLife", "grantKeyword", "loseLife", "preventDamage", "pump", "removeKeyword", "rollDice", "search", "tap", "unattach" }; // 0.3.42: chooseSource, preventDamage (v0.28) // 0.3.36: tap; 0.3.38: destroy (v0.27, EffectsSince)

        var abilityKinds = new Dictionary<string, AbilityKind>(StringComparer.Ordinal)
        {
            ["spell"] = new(true, false,
                new() { ["additionalCosts"] = new("additionalCosts", Since: DslVocabulary.Batch6a2Since), // 0.3.48 (v0.32, D83; 601.2b, 118.8)
                    ["effects"] = new("effects", true), ["targets"] = Enum(DslVocabulary.SpellTargets.OrderBy(s => s, StringComparer.Ordinal).ToArray())
                    with { ValuesSince = new() { [StackCopies.SpellOrAbility] = StackCopies.Since, [StackCopies.WithTargets] = StackCopies.Since, [DslVocabulary.TargetCardInGraveyard] = DslVocabulary.Batch11Since, [DslVocabulary.TargetArtifactOrEnchantment] = DslVocabulary.Batch11Since, [DslVocabulary.TargetCreatureYouDontControl] = DslVocabulary.Batch12Since, [DslVocabulary.TargetArtifactEnchantmentOrTappedCreature] = UpToOne.Since, ["targetArtifactOrCreatureYouControl"] = "0.14", ["targetPermanent"] = DslVocabulary.Batch6aSince, ["targetArtifact"] = DslVocabulary.Batch6aSince, ["targetEnchantment"] = DslVocabulary.Batch6aSince, ["targetCreatureYouControl"] = DslVocabulary.Batch6a3Since, ["targetArtifactOrCreature"] = DslVocabulary.Batch6bSince } } }, // 0.3.47 (v0.31); 0.3.49 (v0.33)
                spellDefined, DslVocabulary.SpellEffectNodes.Append("search").Append("scry").Append("exileTop").Append(CastFree.Node).ToArray(), 1, DslVocabulary.EffectsFor("spell"), Array.Empty<string>(), Array.Empty<string>(), 0, // 0.3.52 (E6c): scry is implemented in a spell (alone or in a list; 701.22a)
                EffectsImplementedSince: new() { ["scry"] = DslVocabulary.Batch6a4Since },
                EffectsSince: new() { [CastFree.Node] = CastFree.Since, ["exileTop"] = PlayFromExile.Since, ["additionalLand"] = DslVocabulary.Batch8aSince, ["choose"] = DslVocabulary.Batch8bSince, ["cantCast"] = DslVocabulary.Batch4Since, ["discard"] = DslVocabulary.Batch6a2Since, ["scry"] = DslVocabulary.Batch6a4Since, ["untap"] = DslVocabulary.Batch6bSince }), // 0.3.51: untap a group (lists) // 0.3.42 (§4): Silence; 0.3.48: discard; 0.3.50: scry
            ["triggered"] = new(true, false,
                new()
                {
                    ["delayUntil"] = Enum(DslVocabulary.DefinedDelaySteps.OrderBy(s => s, StringComparer.Ordinal).ToArray(), false, DslVocabulary.DelaySteps),
                    ["effects"] = new("effects", true),
                    ["interveningIf"] = Cond("interveningIf"),
                    ["limit"] = Enum(new[] { "oncePerTurn" }, false, Array.Empty<string>()) with { ImplementedSince = new() { ["oncePerTurn"] = DslVocabulary.Batch9aSince } }, // E9a row 8
                    [ChosenWords.Field] = new("string", Since: ChosenWords.Since), // D99 (607.2m)
                    ["trigger"] = new("object", true, Fields: new()
                    {
                        ["on"] = Enum(DslVocabulary.TriggerEventsByName.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray(), true)
                            with { ValuesSince = new(DslVocabulary.TriggerEventsSince) }, // G1: 505.1a; 0.3.26: blocks, becomesBlocked, isDealtDamage
                        // 0.3.26 (v0.19, 603.2c): further object events of the same ability ("whenever ~ enters or attacks")
                        ["orOn"] = new("strlist", Values: DslVocabulary.SelfScopedTriggerEvents, NonEmpty: true, Since: DslVocabulary.TriggerOrOnSince,
                            ValuesSince: DslVocabulary.TriggerEventsSince.Where(k => DslVocabulary.SelfScopedTriggerEventSet.Contains(k.Key)).ToDictionary(k => k.Key, k => k.Value)),
                        ["source"] = Sel("triggerSource", true),
                        ["oneOrMore"] = new("bool", Since: "0.9"), // E1: 603.2c, once per event (INT-4)
                        ["combat"] = new("bool", Since: "0.10"),   // E2: combat damage only (510)
                        ["recipient"] = new("selector", Position: "damageRecipient", Since: "0.10"), // E2: "...to a player" (INT-5: once per matching recipient)
                        ["partner"] = new("selector", Position: "triggerPartner", Since: DslVocabulary.Batch1Since), // 0.3.36: blocks / becomesBlocked only
                        ["alone"] = new("bool", Since: DslVocabulary.Batch2Since),                       // 0.3.37: attacks alone (506.5)
                        ["by"] = new("selector", Position: "triggerBy", Since: DslVocabulary.Batch2Since), // 0.3.37: becomesTarget: whose spell or ability
                        ["entered"] = Enum(new[] { "tapped", "untapped" }) with { Since = DslVocabulary.Batch2Since }, // 0.3.37: "if it entered untapped" (self entersBattlefield)
                        ["atLeast"] = Int(false, 2) with { Since = DslVocabulary.Batch3Since }, // 0.3.38 (v0.27, §5; 508.3d): attacks with at least N matching attackers (once)
                        ["orCopied"] = new("bool", Since: DslVocabulary.Batch7bSince), // batch 7b: castSpell "cast or copy" (707.10, 603.2c)
                        ["nth"] = Int(false, 1) with { Since = DslVocabulary.Batch10Since }, // castSpell: the caster's Nth matching spell this turn
                        ["amountAtLeast"] = Int(false, 1) with { Since = DslVocabulary.Batch4Since }, // 0.3.42 (v0.28, §1.6): deals N or more damage (any source)
                    }),
                },
                trigDefined, DslVocabulary.TriggerEffectNodes.Append("search").Append("scry").Append("lookTop").Append("exileTop").Append(CastFree.Node).ToArray(), 2, DslVocabulary.EffectsFor("trigger"), Array.Empty<string>(), Array.Empty<string>(), 0,
                EffectsSince: new() { [CastFree.Node] = CastFree.Since, ["exileTop"] = PlayFromExile.Since, ["delayed"] = PlayFromExile.Since, ["pay"] = DslVocabulary.Batch8bSince, ["choose"] = DslVocabulary.Batch8bSince, ["lookTop"] = DslVocabulary.Batch8bSince, ["tap"] = DslVocabulary.Batch7aSince, ["scry"] = DslVocabulary.Batch6a4Since, ["discard"] = DslVocabulary.Batch6a2Since, ["moveZone"] = DslVocabulary.Batch6a2Since, ["pump"] = DslVocabulary.TriggeredPumpSince, ["destroy"] = DslVocabulary.Batch1Since, ["grantKeyword"] = DslVocabulary.Batch1Since, ["mustBlock"] = DslVocabulary.Batch4Since, ["untap"] = DslVocabulary.Batch4Since, ["additionalCombatPhase"] = DslVocabulary.Batch4Since, ["castFromGraveyard"] = DslVocabulary.Batch4Since, ["attackingCopies"] = DslVocabulary.Batch4Since, ["reflexive"] = DslVocabulary.Batch4Since }, // 0.3.42: mustBlock, untap, additionalCombatPhase, castFromGraveyard // 0.3.36
                EffectsImplementedSince: new() { ["createToken"] = DslVocabulary.TokenAbilitiesSince, ["attach"] = DslVocabulary.TriggerTargetSince, ["rollDice"] = DslVocabulary.DiceSince,
                    ["destroy"] = DslVocabulary.Batch1Since, ["grantKeyword"] = DslVocabulary.Batch1Since, ["addCounters"] = DslVocabulary.Batch2Since,
                    ["moveZone"] = DslVocabulary.Batch6a2Since, ["scry"] = DslVocabulary.Batch6a4Since }), // 0.3.48: moveZone of a chosen permanent only (chosenObjects); 0.3.50: scry
            ["activated"] = new(true, false,
                new()
                {
                    ["activateIf"] = Cond("activateIf"),
                    // 0.3.22 (v0.17, W4): the ability's own cost modifier ("this ability costs {1} less to activate for each ...").
                    ["costModifier"] = new("object", Fields: CostModifierFields(withAffected: false), Since: "0.17"),
                    ["costs"] = new("costs", true),
                    ["effects"] = new("effects", true),
                    ["limit"] = Enum(new[] { "oncePerTurn" }, false, new[] { "oncePerTurn" }),
                    ["timing"] = Enum(new[] { "instant", "sorcery" }, false, new[] { "instant", "sorcery" }),
                    // 0.3.49 (v0.33, D84; 113.6k analog for activated abilities, 602.2): graveyard (Earthquake Dragon).
                    ["zone"] = Enum(new[] { "battlefield", "graveyard", "hand" }, false, new[] { "battlefield", "graveyard", "hand" }) with { ValuesSince = new() { ["graveyard"] = DslVocabulary.Batch6a3Since } },
                },
                actDefined, DslVocabulary.ActivatedEffectNodes.Append("search").Append("removeKeyword").Append("proliferate").ToArray(), 2, 1,
                new[] { "discard", "exert", LibraryDepth.ExileCost, Planeswalkers.CostKind, "mana", "payLife", "removeCounters", "sacrifice", "tap", "untap" }, DslVocabulary.ActivatedCostKinds, 1,
                DslVocabulary.ActivatedCostKinds.Length, DslVocabulary.EffectsFor("activated"), DslVocabulary.ActivatedMaxTargetedEffects,
                EffectsSince: new() { [CastFree.Node] = CastFree.Since, ["exileTop"] = PlayFromExile.Since, ["proliferate"] = DslVocabulary.Batch9bSince, ["createToken"] = DslVocabulary.Batch7aSince, ["removeKeyword"] = DslVocabulary.Batch7bSince, ["destroy"] = DslVocabulary.Batch3Since, ["chooseSource"] = DslVocabulary.Batch4Since, ["preventDamage"] = DslVocabulary.Batch4Since, ["moveZone"] = DslVocabulary.Batch6a3Since }, // 0.3.49: moveZone (v0.33) // 0.3.42: v0.28 // 0.3.38: destroy (v0.27, §5; a Slot before it)
                EffectsImplementedSince: new() { ["rollDice"] = DslVocabulary.DiceSince, ["moveZone"] = DslVocabulary.Batch6a3Since }),
            ["static"] = new(true, false,
                new()
                {
                    ["addSubtypes"] = new("strlist", ValuesFrom: "subtypes"),
                    ["addTypes"] = new("strlist", Values: DslVocabulary.CardTypeNames.OrderBy(s => s, StringComparer.Ordinal).ToArray()),
                    ["affected"] = Sel("staticAffected", true) with { RequiredUnless = "players" }, // 0.3.42: a cantCast static names players instead
                    ["colors"] = new("strlist", Values: new[] { "B", "C", "G", "R", "U", "W" }),
                    ["duration"] = Enum(DslVocabulary.DefinedDurations.OrderBy(s => s, StringComparer.Ordinal).ToArray(), true, DslVocabulary.Durations),
                    ["keyword"] = new("enum", Values: DslVocabulary.GrantableKeywords.Concat(DslVocabulary.ParamKeywords).OrderBy(k => k, StringComparer.Ordinal).ToArray(),
                        ValuesSince: DslVocabulary.ParamKeywords.ToDictionary(k => k, _ => DslVocabulary.Batch1Since).Concat(DslVocabulary.KeywordsSince).ToDictionary(k => k.Key, k => k.Value)),
                    // 0.3.36 (v0.25): a granted keyword's parameter: protection's `from`, landwalk's `walk`, ward's `cost` (702.16a, 702.14a, 702.21a).
                    ["from"] = ProtectionFrom with { Since = DslVocabulary.Batch1Since },
                    ["walk"] = Sel("landwalk") with { Since = DslVocabulary.Batch1Since },
                    ["cost"] = new("mana", Since: DslVocabulary.Batch1Since),
                    ["player"] = Enum(new[] { "opponent", "you" }),
                    ["power"] = new FieldSpec("amount", Position: "static", AmountObjectSince: DslVocabulary.Batch5Since), // 0.3.45 (v0.29): an amount object (count, keywordValue)
                    ["removeSubtypes"] = new("strlist", ValuesFrom: "subtypes"),
                    ["removeTypes"] = new("strlist", Values: DslVocabulary.CardTypeNames.OrderBy(s => s, StringComparer.Ordinal).ToArray()),
                    ["static"] = Enum(DslVocabulary.DefinedStaticEffects.Concat(DslVocabulary.RuleStaticNodes).OrderBy(s => s, StringComparer.Ordinal).ToArray(), true,
                            DslVocabulary.StaticEffects.Concat(DslVocabulary.RuleStaticNodes).ToArray())
                        with { ValuesSince = new() { ["grantAbility"] = DslVocabulary.Batch1Since, ["attackCost"] = DslVocabulary.Batch4Since, ["cantCast"] = DslVocabulary.Batch4Since, ["noMaximumHandSize"] = DslVocabulary.Batch4Since, ["castAsThoughFlash"] = DslVocabulary.Batch8aSince, [DslVocabulary.CastForManaValue] = DslVocabulary.Batch12Since, ["extraTrigger"] = DslVocabulary.Batch8aSince, ["freeFirstEquip"] = DslVocabulary.Batch9aSince, ["equipAtInstantSpeed"] = DslVocabulary.Batch9aSince, [LegendRule.Node] = LegendRule.Since, [CantBeCountered.Node] = CantBeCountered.Since, [WholeStatics.AttackLimit] = WholeStatics.Since, [WholeStatics.LoyaltyAtInstantSpeed] = WholeStatics.Since, [WholeStatics.ExtraDice] = WholeStatics.Since, [LibraryTop.See] = LibraryTop.Since, [LibraryTop.Cast] = LibraryTop.Since, [GraveyardStatic.Node] = GraveyardStatic.Since, [AttackDuties.IfAble] = AttackDuties.Since } }, // 0.3.42 (D77): rule statics
                    // 0.3.42 (v0.28, §4): cantCast's players ("each player") and its limit ("can't cast more than [moreThan] spell(s) each turn").
                    ["players"] = Enum(new[] { "eachPlayer", "you" }) with { Since = DslVocabulary.Batch4Since, ValuesSince = new() { ["you"] = DslVocabulary.Batch8aSince } },
                    ["spells"] = Sel("spellSpent") with { Since = DslVocabulary.Batch8aSince }, // E8a row 7: the spells castAsThoughFlash is about (as they will be on the stack)
                    ["moreThan"] = Int() with { Since = DslVocabulary.Batch4Since },
                    [GraveyardStatic.During] = Enum(new[] { GraveyardStatic.YourTurn }) with { Since = GraveyardStatic.Since }, [GraveyardStatic.With] = Enum(new[] { GraveyardStatic.Counter }) with { Since = GraveyardStatic.Since }, // D113
                    [WholeStatics.ExtraField] = Int(false, 1) with { Since = WholeStatics.Since }, // D109 (706.6): extraDice: so many dice more, and so many of the lowest ignored
                    // 0.3.42 (v0.28, D77): attackCost's defender, "you" (the player the creatures would attack). D107: or "you or planeswalkers you control".
                    ["defender"] = Enum(new[] { "you", Planeswalkers.Covers }) with { Since = DslVocabulary.Batch4Since, ValuesSince = new() { [Planeswalkers.Covers] = Planeswalkers.Since } },
                    ["per"] = Sel("effectCount") with { Since = DslVocabulary.Batch10Since }, // E10 (508.1h): attackCost, `cost` for each of these
                    // 0.3.36 (v0.25, 113.10): grantAbility's ability, a triggered or activated ability judged as a card's.
                    ["ability"] = new("ability", Since: DslVocabulary.Batch1Since),
                    ["toughness"] = new FieldSpec("amount", Position: "static", AmountObjectSince: DslVocabulary.Batch5Since),
                    ["while"] = Cond("while"),
                    // 0.3.36 (v0.25, 113.6b): the zone the static functions from (Anger: graveyard).
                    ["zone"] = Enum(new[] { "battlefield", "graveyard" }) with { Since = DslVocabulary.Batch1Since },
                },
                Array.Empty<string>(), Array.Empty<string>(), 0, 0, Array.Empty<string>(), Array.Empty<string>(), 0),
            // 0.3.21 (v0.16, walkthrough 2026-11-28 §6): a static cost modifier (601.2f). Part 1: spells, fixed mana amounts.
            ["costModifier"] = new(true, false, CostModifierFields(withAffected: true),
                Array.Empty<string>(), Array.Empty<string>(), 0, 0, Array.Empty<string>(), Array.Empty<string>(), 0, Since: "0.16"),
            ["ward"] = new(true, false,
                new() { ["costs"] = new("costs", true) },
                Array.Empty<string>(), Array.Empty<string>(), 0, 0, new[] { "mana" }, DslVocabulary.WardCostKinds, 1),
            ["replacement"] = new(true, true, new(), Array.Empty<string>(), Array.Empty<string>(), 0, 0, Array.Empty<string>(), Array.Empty<string>(), 0),
            // AE: equip is implemented (its expansion is checked as an activated ability, so its costs are the activated ones).
            ["keyword"] = new(true, false,
                new()
                {
                    ["costs"] = new("costs"),
                    // 0.3.26 (v0.19): bushido N (702.45a); its expansion is the triggered ability (blocks or becomes blocked, pump).
                    ["keyword"] = Enum(new[] { "bushido", "enchant", "equip", "landwalk", "livingWeapon", "myriad", "protection", "reconfigure" }, true, new[] { "bushido", "equip", "landwalk", "myriad", "protection" })
                        with { ImplementedSince = new() { ["enchant"] = AuraRules.Since }, ValuesSince = new() { ["bushido"] = DslVocabulary.BushidoSince, ["landwalk"] = DslVocabulary.Batch1Since, ["myriad"] = DslVocabulary.Batch4Since, ["protection"] = DslVocabulary.Batch1Since } }, // 0.3.42: myriad (702.116)
                    ["from"] = ProtectionFrom with { Since = DslVocabulary.Batch1Since }, // 0.3.36 (702.16a)
                    ["walk"] = Sel("landwalk") with { Since = DslVocabulary.Batch1Since }, // 0.3.36 (702.14a)
                    ["n"] = Int(false, 1) with { Since = DslVocabulary.BushidoSince }, // 0.3.26: a keyword's number (bushido N)
                    ["target"] = Sel("equipTarget") with { Since = DslVocabulary.Batch1Since }, // 0.3.36 (702.6c): equip only
                    ["selector"] = Sel("enchant") with { Since = AuraRules.Since }, // D98 (702.5a): enchant only, and enchant needs it
                    // D112 (601.2f): "This ability costs {3} less to activate if you're the monarch": equip only, with this gate and nothing else.
                    ["costModifier"] = new("object", Fields: new() { ["amount"] = new("object", true, Fields: new() { ["mana"] = new("mana", true) }), ["direction"] = Enum(new[] { "reduce" }, true), [Monarch.CostGate] = new("bool", true) }, Since: Monarch.Since),
                },
                Array.Empty<string>(), Array.Empty<string>(), 0, 0,
                new[] { "discard", "exert", "mana", "payLife", "removeCounters", "sacrifice", "tap", "untap" }, DslVocabulary.KeywordCostKinds, 1, DslVocabulary.KeywordCostKinds.Length),
        };

        var statics = new Dictionary<string, StaticNode>
        {
            ["changeColors"] = new(new[] { "colors" }, new[] { "colors" }, false),
            ["changeTypes"] = new(new[] { "addSubtypes", "addTypes", "removeSubtypes", "removeTypes" }, Array.Empty<string>(), true, true, DslVocabulary.Batch1Since), // 0.3.36: equipped creature (layer 4, HostOf ids only), from v0.25
            ["definePT"] = new(new[] { "power", "toughness" }, new[] { "power", "toughness" }, false),
            ["grantKeyword"] = new(new[] { "cost", "from", "keyword", "walk" }, new[] { "keyword" }, false, true), // AE: equipped creature (layer 6); 0.3.36: from/walk/cost
            ["modifyPT"] = new(new[] { "power", "toughness" }, new[] { "power", "toughness" }, false, true),  // AE: equipped creature (layer 7c)
            ["removeAllAbilities"] = new(Array.Empty<string>(), Array.Empty<string>(), false),
            ["removeKeyword"] = new(new[] { "keyword" }, new[] { "keyword" }, false),
            ["setController"] = new(new[] { "player" }, new[] { "player" }, false),
            ["grantAbility"] = new(new[] { "ability" }, new[] { "ability" }, false, true), // 0.3.36: layer 6, equipped creature
            ["setPT"] = new(new[] { "power", "toughness" }, new[] { "power", "toughness" }, false),
            ["attackCost"] = new(new[] { "cost", "defender", "per" }, new[] { "cost", "defender" }, false), // 0.3.42 (v0.28, D77; 508.1d, 508.1h)
            ["cantCast"] = new(new[] { "moreThan", "players" }, new[] { "moreThan", "players" }, false), // 0.3.42 (v0.28, §4; 101.2)
            ["castAsThoughFlash"] = new(new[] { "players", "spells" }, new[] { "players", "spells" }, false), // E8a row 7 (601.3b, 702.8a)
            [DslVocabulary.CastForManaValue] = new(new[] { "players", "spells" }, new[] { "players", "spells" }, false), // D101 (118.9)
            [CantBeCountered.Node] = new(new[] { "players", "spells" }, new[] { "players", "spells" }, false), // D106 (101.2)
            ["freeFirstEquip"] = new(new[] { "players" }, new[] { "players" }, false), ["equipAtInstantSpeed"] = new(new[] { "players" }, new[] { "players" }, false), // E9a
            ["extraTrigger"] = new(Array.Empty<string>(), Array.Empty<string>(), false), // E8a row 10 (603.2d)
            [WholeStatics.AttackLimit] = new(new[] { "moreThan" }, new[] { "moreThan" }, false), [WholeStatics.LoyaltyAtInstantSpeed] = new(Array.Empty<string>(), Array.Empty<string>(), false), // D108 (508.1c; 606.3)
            [LibraryTop.See] = new(new[] { "players" }, new[] { "players" }, false), [LibraryTop.Cast] = new(new[] { "players", "spells" }, new[] { "players", "spells" }, false), [GraveyardStatic.Node] = new(new[] { GraveyardStatic.During, "players", "spells", GraveyardStatic.With }, new[] { GraveyardStatic.During, "players", "spells", GraveyardStatic.With }, false), // D110 (401.5, 601.3)
            [WholeStatics.ExtraDice] = new(new[] { WholeStatics.ExtraField, "players" }, new[] { WholeStatics.ExtraField, "players" }, false), // D109 (706.6)
            [AttackDuties.IfAble] = new(Array.Empty<string>(), Array.Empty<string>(), false), // D117 (508.1d)
            [LegendRule.Node] = new(Array.Empty<string>(), Array.Empty<string>(), false), // D104 (704.5j)
            ["noMaximumHandSize"] = new(Array.Empty<string>(), Array.Empty<string>(), false), // 0.3.42 (v0.28, §8; 402.2)
        };

        // Trigger effect target words the pre-0.6 loader accepts, per node (TryTrigger reads this table).
        var trigShapes = DslVocabulary.TriggerShapes.ToDictionary(k => k.Key, k => k.Value);
        // 0.3.30: a v0.6+ word of an existing node that exists from a later MINOR (the checker reads TriggerShapesSince); not in the pre-0.6 table.
        foreach (var k in DslVocabulary.TriggerShapesSince.Keys)
        { var (kn, kw) = (k.Split('.')[0], k.Split('.')[1]); trigShapes[kn] = trigShapes.GetValueOrDefault(kn, Array.Empty<string>()).Append(kw).OrderBy(x => x, StringComparer.Ordinal).ToArray(); }

        // Keyword expansions (walkthrough 3.6, amended 12.6). $costs is the keyword ability's own cost list.
        // A1 ships these as data and proves they pass the same oracle as hand-written abilities. AE implements equip; the others
        // stay Unimplemented (enchant: Auras slice; livingWeapon, reconfigure: attachment follow-ups).
        var expansions = new Dictionary<string, string>
        {
            // 0.3.26 (v0.19, 702.45a): "Whenever this creature blocks or becomes blocked, it gets +N/+N until end of turn." $n = N.
            ["bushido"] = "[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"blocks\",\"orOn\":[\"becomesBlocked\"],\"source\":{\"self\":true}},\"effects\":[{\"node\":\"pump\",\"target\":{\"self\":true},\"power\":\"$n\",\"toughness\":\"$n\",\"duration\":\"untilEndOfTurn\"}]}]",
            ["equip"] = "[{\"kind\":\"activated\",\"costs\":\"$costs\",\"timing\":\"sorcery\",\"effects\":[{\"node\":\"attach\",\"attachment\":{\"self\":true},\"to\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}}]}]",
            ["enchant"] = "[]",
            // 0.3.42 (v0.28, §9; 702.116a): myriad is an attacks trigger; each instance triggers separately (702.116b).
            ["myriad"] = "[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"attacks\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"attackingCopies\",\"for\":\"otherOpponents\",\"exileAtEndOfCombat\":true,\"optional\":true}]}]",
            ["livingWeapon"] = "[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"createToken\",\"name\":\"Phyrexian Germ\",\"types\":[\"Creature\"],\"power\":0,\"toughness\":0,\"target\":{\"controller\":\"you\",\"of\":\"player\"}},{\"node\":\"attach\",\"attachment\":{\"self\":true},\"to\":{\"mode\":\"target\",\"of\":\"permanent\",\"ref\":\"createdByPreviousEffect\"}}]}]",
            ["reconfigure"] = "[{\"kind\":\"activated\",\"costs\":\"$costs\",\"timing\":\"sorcery\",\"effects\":[{\"node\":\"attach\",\"attachment\":{\"self\":true},\"to\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"you\"}}]},{\"kind\":\"activated\",\"costs\":\"$costs\",\"timing\":\"sorcery\",\"activateIf\":{\"condition\":\"selfState\",\"state\":\"attached\"},\"effects\":[{\"node\":\"unattach\",\"attachment\":{\"self\":true}}]}]",
        };

        return new V06Tables(WithTgt(WithCost(WithSearch(allPos))).Append("effectSource").Concat(new[] { "spellSpent", "couldProduce", "abilitySource", CastFree.Position }).ToArray(), sel, shorthands, amounts, costs, conds, abilityKinds, nodes, statics, trigShapes, expansions, BuildConstraints(sel), DslVocabulary.ActivatedTargets, DefaultUnimplementedSubtypes);
    }

    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement.Clone();
    private static Match M(string path, string op, string? json = null) => new(path, op, json == null ? null : J(json));

    private static Constraint[] BuildConstraints(Dictionary<string, SelField> sel)
    {
        var l = new List<Constraint>
        {
            // card scope
            new("spellBodyNotOnLand", "card", "forbids", new[] { M("spell", "present"), M("types[*]", "eq", "\"Land\"") }, Array.Empty<Match>()),
            new("creatureSpellBodyIsCloneShape", "card", "implies", new[] { M("spell", "present"), M("types[*]", "eq", "\"Creature\"") }, new[] { M("spell.effects[0].node", "eq", "\"copyPermanent\"") }),
            // 0.3.5 AE fix: a spell body belongs to instants and sorceries (Creature: the clone shape only). An Artifact with one
            // was over-promised by the tables (the loader rejects it); found when the grid's keyword filler became an Equipment.
            new("spellBodyNotOnArtifact", "card", "forbids", new[] { M("spell", "present"), M("types[*]", "eq", "\"Artifact\"") }, Array.Empty<Match>()),
            // 0.3.6 T1 (ruling 669541a): the same lesson, added with the type so the tables never over-promise a spell body on an enchantment.
            new("spellBodyNotOnEnchantment", "card", "forbids", new[] { M("spell", "present"), M("types[*]", "eq", "\"Enchantment\"") }, Array.Empty<Match>()),
            new("spellBodyNotOnPlaneswalker", "card", "forbids", new[] { M("spell", "present"), M("types[*]", "eq", "\"Planeswalker\"") }, Array.Empty<Match>()), // D107
            // 0.3.5 T1 (ruling edb1cc6): equip can only ever attach an Equipment (301.5, 701.3b), so on any other card it would be
            // a silent no-op. (`keyword` with value "equip" exists only on keyword abilities: no static keyword is named equip.)
            new("keywordCostModifierIsEquipIfMonarch", "ability", "implies", new[] { M("kind", "eq", "\"keyword\""), M("costModifier", "present") }, new[] { M("keyword", "eq", "\"equip\""), M("costModifier." + Monarch.CostGate, "eq", "true") }), // D112
            new("equipNeedsEquipmentSubtype", "card", "implies", new[] { M("abilities[*].keyword", "eq", "\"equip\"") }, new[] { M("subtypes[*]", "eq", "\"Equipment\"") }),
            // ability scope
            // E2 (ruling b40c0c9): selfScopedTriggerNeedsSelfSource is retired: every object event takes a watcher source.
            // A damage watcher exists only for combat damage (one combat damage step is one event, INT-4).
            new("damageWatcherNeedsCombat", "ability", "implies",
                new[] { M("trigger.on", "eq", "\"dealsDamage\""), M("trigger.source.of", "eq", "\"permanent\"") },
                new[] { M("trigger.combat", "eq", "true") }),
            new("combatNeedsDealsDamage", "ability", "forbids", new[] { M("trigger.combat", "present"), M("trigger.on", "ne", "\"dealsDamage\"") }, Array.Empty<Match>()),
            new("recipientNeedsDealsDamage", "ability", "forbids", new[] { M("trigger.recipient", "present"), M("trigger.on", "ne", "\"dealsDamage\"") }, Array.Empty<Match>()),
            // E1: a dies/enters/leaves trigger is self-sourced or watches permanents (603.6a, 603.6c).
            new("watcherEventSourceIsPermanent", "ability", "forbids",
                new[] { M("trigger.on", "in", "[\"attacks\",\"attacksUnblocked\",\"becomesBlocked\",\"becomesTapped\",\"becomesTarget\",\"blocks\",\"dealsDamage\",\"dies\",\"entersBattlefield\",\"isDealtDamage\",\"leavesBattlefield\"]"), M("trigger.source.of", "in", "[\"any\",\"card\",\"player\",\"spell\"]"), M("trigger.amountAtLeast", "absent") },
                Array.Empty<Match>()),
            // 0.3.42 (v0.28, §1.6): "a source you control deals N or more damage" watches any source (spells too), dealsDamage only.
            new("amountAtLeastNeedsDealsDamage", "ability", "forbids", new[] { M("trigger.amountAtLeast", "present"), M("trigger.on", "ne", "\"dealsDamage\"") }, Array.Empty<Match>()),
            new("amountAtLeastNeedsAnySource", "ability", "implies", new[] { M("trigger.amountAtLeast", "present") }, new[] { M("trigger.source.of", "eq", "\"any\"") }),
            new("amountAtLeastNotWithOrOn", "ability", "forbids", new[] { M("trigger.amountAtLeast", "present"), M("trigger.orOn", "present") }, Array.Empty<Match>()),
            // 0.3.26 (v0.19, ruling 684f7ce item 3): `orOn` lists further OBJECT events of one ability (603.2c).
            new("orOnNeedsObjectEvent", "ability", "forbids", new[] { M("trigger.orOn", "present"), M("trigger.on", "in", "[\"beginningOfCombat\",\"draw\",\"endStep\",\"firstMainPhase\",\"upkeep\"]") }, Array.Empty<Match>()),
            // The damage qualifiers belong to one dealsDamage event, so not to an ability with several events.
            new("combatNotWithOrOn", "ability", "forbids", new[] { M("trigger.orOn", "present"), M("trigger.combat", "present") }, Array.Empty<Match>()),
            new("recipientNotWithOrOn", "ability", "forbids", new[] { M("trigger.orOn", "present"), M("trigger.recipient", "present") }, Array.Empty<Match>()),
            // A damage watcher needs `combat` (damageWatcherNeedsCombat), which an ability with several events can't take.
            new("damageWatcherNotInOrOn", "ability", "forbids", new[] { M("trigger.orOn[*]", "eq", "\"dealsDamage\""), M("trigger.source.of", "eq", "\"permanent\"") }, Array.Empty<Match>()),
            // One damage event can be both "deals" and "is dealt" (a creature damaging itself); not implemented as one ability.
            new("dealsAndIsDealtDamage", "ability", "forbids", new[] { M("trigger.on", "eq", "\"dealsDamage\""), M("trigger.orOn[*]", "eq", "\"isDealtDamage\"") }, Array.Empty<Match>()),
            new("isDealtAndDealsDamage", "ability", "forbids", new[] { M("trigger.on", "eq", "\"isDealtDamage\""), M("trigger.orOn[*]", "eq", "\"dealsDamage\"") }, Array.Empty<Match>()),
            new("orOnDealsAndIsDealtDamage", "ability", "forbids", new[] { M("trigger.orOn[*]", "eq", "\"dealsDamage\""), M("trigger.orOn[*]", "eq", "\"isDealtDamage\"") }, Array.Empty<Match>()),
            // 0.3.37 (v0.26): castSpell watches spells, and only it does; alone/by/entered belong to one event each; "that much" is the
            // damage of a damage event; hone counters only from triggered abilities; "that player" on events that name one.
            new("castSpellSourceIsSpell", "ability", "implies", new[] { M("trigger.on", "eq", "\"castSpell\"") }, new[] { M("trigger.source.of", "eq", "\"spell\"") }),
            new("castSpellNotInOrOn", "ability", "forbids", new[] { M("trigger.on", "eq", "\"castSpell\""), M("trigger.orOn", "present") }, Array.Empty<Match>()),
            new("orCopiedNeedsCastSpell", "ability", "forbids", new[] { M("trigger.orCopied", "present"), M("trigger.on", "ne", "\"castSpell\"") }, Array.Empty<Match>()), // batch 7b
            new("nthNeedsCastSpell", "ability", "forbids", new[] { M("trigger.nth", "present"), M("trigger.on", "ne", "\"castSpell\"") }, Array.Empty<Match>()), // "their first spell each turn"
            new("nthNotWithOrCopied", "ability", "forbids", new[] { M("trigger.nth", "present"), M("trigger.orCopied", "present") }, Array.Empty<Match>()), // a copy isn't cast (707.10)
            new("aloneNeedsAttacks", "ability", "forbids", new[] { M("trigger.alone", "present"), M("trigger.on", "ne", "\"attacks\"") }, Array.Empty<Match>()),
            new("aloneNotWithOrOn", "ability", "forbids", new[] { M("trigger.alone", "present"), M("trigger.orOn", "present") }, Array.Empty<Match>()),
            // 0.3.38 (v0.27, §5; 508.3d): "whenever you attack with at least N [selector]": attacks, a watched attacker, one trigger.
            new("atLeastNeedsAttacks", "ability", "forbids", new[] { M("trigger.atLeast", "present"), M("trigger.on", "ne", "\"attacks\"") }, Array.Empty<Match>()),
            new("atLeastNeedsWatcher", "ability", "implies", new[] { M("trigger.atLeast", "present") }, new[] { M("trigger.source.of", "eq", "\"permanent\"") }),
            new("atLeastNotWithAlone", "ability", "forbids", new[] { M("trigger.atLeast", "present"), M("trigger.alone", "present") }, Array.Empty<Match>()),
            new("atLeastNotWithOrOn", "ability", "forbids", new[] { M("trigger.atLeast", "present"), M("trigger.orOn", "present") }, Array.Empty<Match>()),
            // 0.3.42 (v0.28, §8, Goldspan): `by` with orOn when orOn holds becomesTarget (`by` reads that event only).
            new("byNeedsBecomesTarget", "ability", "forbids", new[] { M("trigger.by", "present"), M("trigger.on", "ne", "\"becomesTarget\"") }, Array.Empty<Match>(),
                ExceptSince: DslVocabulary.Batch4Since, Except: new[] { M("trigger.orOn[*]", "eq", "\"becomesTarget\"") }),
            new("byNotWithOrOn", "ability", "forbids", new[] { M("trigger.by", "present"), M("trigger.orOn", "present") }, Array.Empty<Match>(),
                ExceptSince: DslVocabulary.Batch4Since, Except: new[] { M("trigger.orOn[*]", "eq", "\"becomesTarget\"") }),
            // 0.3.42 (§8): `by` names what targets: a spell, or (player, any) a spell or an ability.
            new("byOfSpellPlayerOrAny", "ability", "forbids", new[] { M("trigger.by.of", "in", "[\"card\",\"permanent\"]") }, Array.Empty<Match>()),
            new("enteredNeedsSelfEnters", "ability", "forbids", new[] { M("trigger.entered", "present"), M("trigger.on", "ne", "\"entersBattlefield\"") }, Array.Empty<Match>()),
            new("enteredNeedsSelfSource", "ability", "implies", new[] { M("trigger.entered", "present") }, new[] { M("trigger.source.self", "eq", "true") }),
            new("enteredNotWithOrOn", "ability", "forbids", new[] { M("trigger.entered", "present"), M("trigger.orOn", "present") }, Array.Empty<Match>()),
            new("eventAmountNeedsDamageEvent", "ability", "forbids", new[] { M("effects[*].amount.kind", "eq", "\"eventAmount\""), M("trigger.on", "ne", "\"isDealtDamage\""), M("trigger.on", "ne", "\"dealsDamage\"") }, Array.Empty<Match>()),
            new("eventAmountNeedsTrigger", "ability", "forbids", new[] { M("effects[*].amount.kind", "eq", "\"eventAmount\""), M("kind", "ne", "\"triggered\"") }, Array.Empty<Match>()),
            new("eventAmountIsDamage", "ability", "forbids", new[] { M("effects[*].amount.kind", "eq", "\"eventAmount\""), M("effects[*].node", "ne", "\"damage\"") }, Array.Empty<Match>()),
            new("eventAmountNotWithOrOn", "ability", "forbids", new[] { M("effects[*].amount.kind", "eq", "\"eventAmount\""), M("trigger.orOn", "present") }, Array.Empty<Match>()),
            new("triggerPlayerNeedsPlayerEvent", "ability", "forbids", new[] { M("effects[*].target.ref", "eq", "\"triggerPlayer\""),
                M("trigger.on", "in", "[\"attacks\",\"attacksUnblocked\",\"becomesBlocked\",\"becomesTapped\",\"beginningOfCombat\",\"blocks\",\"dealsDamage\",\"draw\",\"endStep\",\"entersBattlefield\",\"firstMainPhase\",\"gainsLife\",\"isDealtDamage\",\"leavesGraveyard\",\"rollsDice\",\"upkeep\"]") }, Array.Empty<Match>()),
            new("triggerPlayerNotWithOrOn", "ability", "forbids", new[] { M("effects[*].target.ref", "eq", "\"triggerPlayer\""), M("trigger.orOn", "present") }, Array.Empty<Match>()),
            new("triggerPlayerNeedsTrigger", "ability", "forbids", new[] { M("effects[*].target.ref", "eq", "\"triggerPlayer\""), M("kind", "ne", "\"triggered\"") }, Array.Empty<Match>()),
            // E9b (701.21a): "that player sacrifices" needs an event with a source's controller, and is that player's choice of what, not whether
            new("playerSacrificeNeedsDamageFrom", "ability", "implies", new[] { M("effects[*].target.controller", "eq", "\"triggerPlayer\"") }, new[] { M("trigger.amountAtLeast", "present") }),
            new("perOpponentTargetNotOptional", "ability", "forbids", new[] { M("effects[*].target.controller", "eq", "\"eachOpponent\""), M("effects[*].optional", "present") }, Array.Empty<Match>()), // E9b: "up to one" is the choice
            new("playerSacrificeNotOptional", "ability", "forbids", new[] { M("effects[*].target.controller", "eq", "\"triggerPlayer\""), M("effects[*].optional", "present") }, Array.Empty<Match>()),
            // 0.3.26 (702.45a): bushido has a number and no cost; only bushido takes a number.
            new("bushidoNeedsN", "ability", "implies", new[] { M("kind", "eq", "\"keyword\""), M("keyword", "eq", "\"bushido\"") }, new[] { M("n", "present") }),
            new("nNeedsBushido", "ability", "forbids", new[] { M("n", "present"), M("keyword", "ne", "\"bushido\"") }, Array.Empty<Match>()),
            new("bushidoTakesNoCosts", "ability", "forbids", new[] { M("keyword", "eq", "\"bushido\""), M("costs", "present") }, Array.Empty<Match>()),
            new("myriadTakesNoCosts", "ability", "forbids", new[] { M("keyword", "eq", "\"myriad\""), M("costs", "present") }, Array.Empty<Match>()), // 0.3.42 (702.116a)
            // E1: a permanent-watching source exists only for the object events above.
            new("watcherSourceNeedsWatcherEvent", "ability", "forbids",
                new[] { M("trigger.source.of", "eq", "\"permanent\""), M("trigger.on", "in", "[\"beginningOfCombat\",\"draw\",\"endStep\",\"firstMainPhase\",\"gainsLife\",\"upkeep\"]") }, // 0.3.26 fix: + firstMainPhase (the tables over-promised it)
                Array.Empty<Match>()),
            // E1: "one or more" counts matching objects of one event; a self source is one object.
            new("oneOrMoreNeedsWatcherSource", "ability", "implies",
                new[] { M("trigger.oneOrMore", "eq", "true"), M("trigger.on", "ne", "\"leavesGraveyard\"") }, new[] { M("trigger.source.of", "eq", "\"permanent\"") }),
            // E9a row 6: the source is the cards that leave; no effect reads one of them.
            new("leavesGraveyardNeedsSource", "ability", "implies", new[] { M("trigger.on", "eq", "\"leavesGraveyard\"") }, new[] { M("trigger.source.of", "eq", "\"card\"") }),
            new("leavesGraveyardHasNoTriggerObject", "ability", "forbids", new[] { M("trigger.on", "eq", "\"leavesGraveyard\""), M("effects[*].target.ref", "eq", "\"triggerObject\"") }, Array.Empty<Match>()),
            new("asLongAsNeedsWhile", "ability", "implies", new[] { M("duration", "eq", "\"asLongAs\"") }, new[] { M("while", "present") }),
            new("whileNeedsAsLongAs", "ability", "implies", new[] { M("duration", "ne", "\"asLongAs\"") }, new[] { M("while", "absent") }),
            new("sorceryTimingNotFromHand", "ability", "forbids", new[] { M("timing", "eq", "\"sorcery\""), M("zone", "eq", "\"hand\"") }, Array.Empty<Match>()),
            // G1 (0.3.14): `keywords` (several) is Concerted Care's spell shape; activated grantKeyword keeps one `keyword`. Found in
            // verification: without this the tables over-promised it (the loader rejects it).
            new("grantKeywordsNotActivated", "ability", "forbids",
                new[] { M("kind", "eq", "\"activated\""), M("effects[*].node", "eq", "\"grantKeyword\""), M("effects[*].keywords", "present") }, Array.Empty<Match>(),
                ExceptSince: DescribedTargets.Since, Except: new[] { M("kind", "eq", "\"activated\"") }), // D127: several keywords as the ability's one effect
            // G1: Glóin's triggered addMana is one color; a choice of color stays activated-only (the trigger has no decision).
            new("triggeredAddManaOneColor", "ability", "forbids",
                new[] { M("kind", "eq", "\"triggered\""), M("effects[*].node", "eq", "\"addMana\""), M("effects[*].orColors", "present") }, Array.Empty<Match>()),
            // 0.3.21 (v0.16): a cost modifier's subject is a spell in part 1 (W2); part 2 widens this with appliesTo activated.
            new("costModifierAffectsSpells", "ability", "implies", new[] { M("kind", "eq", "\"costModifier\""), M("appliesTo", "eq", "\"spell\"") }, new[] { M("affected.of", "eq", "\"spell\"") }),
            // 0.3.22 (v0.17, 602.2b): an activated-ability modifier's subject is the ability, read through its source permanent;
            // `keywordAbility` (equip abilities only, 702.6) is for activated-ability modifiers only.
            new("costModifierActivatedAffectsPermanents", "ability", "implies", new[] { M("kind", "eq", "\"costModifier\""), M("appliesTo", "eq", "\"activated\"") }, new[] { M("affected.of", "eq", "\"permanent\"") }),
            new("costModifierKeywordActivatedOnly", "ability", "forbids", new[] { M("kind", "eq", "\"costModifier\""), M("appliesTo", "eq", "\"spell\""), M("keywordAbility", "present") }, Array.Empty<Match>()),
            // selector scope
            // 0.3.42 (v0.28, §6): from v0.28 a chosen card in a graveyard is a legal shape (implemented: castFromGraveyard's target).
            new("targetModeNotOnCard", "selector", "forbids", new[] { M("mode", "eq", "\"target\""), M("of", "eq", "\"card\"") }, Array.Empty<Match>(),
                DslVocabulary.Batch4Since, new[] { M("zone", "eq", "\"graveyard\"") }),
        };
        // "self" excludes every other field except mode (generated from the field table, so a new field joins it).
        // 0.3.3 (ruling 9be8fc7 F4): only for fields that can share a position with `self`; a pair with no common position
        // (e.g. `definition`, conditionObject only) is already rejected by the position check, so its constraint was unreachable.
        foreach (var f in sel.Keys.OrderBy(s => s, StringComparer.Ordinal))
            if (f is not ("self" or "mode") && sel[f].Positions.Intersect(sel["self"].Positions).Any())
                l.Add(new($"selfExcludes_{f}", "selector", "forbids", new[] { M("self", "present"), M(f, "present") }, Array.Empty<Match>()));
        return l.ToArray();
    }

    // ---------------------------------------------------------------- manifest projection
    /// <summary>0.3.3 (ruling 9be8fc7, fixture finding): the card-level keys of a v0.6+ card (the schema's card properties).
    /// Any other key is Structure in a v0.6+ file; lowered pre-0.6 cards are not checked for it (they load as before).</summary>
    public static readonly string[] CardFields = { "abilities", "alternativeCost", "colorIdentity", "entersTapped", "faces", "id", "keywords", "layout", "loyalty",
        "manaCost", "modes", "name", "oracleId", "power", "spell", "subtypes", "supertypes", "text", "toughness", "types", "adventure", "costModifier", "colors", EquipmentRules.Field, SneakField.Name, Prepared.Layout };
    /// <summary>F (0.3.13): card fields that a file must declare a later schema MINOR for (else they are unknown, Structure).</summary>
    public static readonly Dictionary<string, string> CardFieldsSince = new(StringComparer.Ordinal) { ["alternativeCost"] = DslVocabulary.Batch9aSince, ["adventure"] = "0.13", ["costModifier"] = "0.16", ["colors"] = "0.17", [EquipmentRules.Field] = EquipmentRules.Since, [SneakField.Name] = SneakField.Since, [Prepared.Layout] = Prepared.Since }; // 0.3.22: colors = the colour indicator (204)

    /// <summary>0.3.21 (v0.16): the selector position of a cost modifier's `affected` (walkthrough 2026-11-28 §6 W2).</summary>
    public const string CostAffected = "costAffected";
    /// <summary>0.3.22 (v0.17): the selector position of a cost modifier's `targeting` (an announced target).</summary>
    public const string CostTargets = "costTargets";
    /// <summary>0.3.22: the selector fields a counted cost amount (`per`, `totalManaValue`) implements; any other field legal at
    /// effectCount is Unimplemented there by name (manifest `costModifier.countFields`). Its `of` must be `permanent`.</summary>
    /// <summary>0.3.25 (v0.18, ruling 9571415): effect node -> the amount slots a computed amount is implemented in. Any other amount
    /// slot holding a computed kind is Unimplemented by name (manifest `amount.computedSlots`).</summary>
    public static readonly Dictionary<string, string[]> ComputedAmountSlots = new(StringComparer.Ordinal)
    {
        ["addCounters"] = new[] { "count" }, ["createToken"] = new[] { "count" }, ["damage"] = new[] { "amount" }, ["draw"] = new[] { "count" },
        ["gainLife"] = new[] { "amount" }, ["loseLife"] = new[] { "amount" }, ["pump"] = new[] { "power", "toughness" },
        ["exileTop"] = new[] { "count" }, // D99
        ["castFree"] = new[] { "manaValue" }, // D100
        ["scry"] = new[] { "count" }, // 0.3.50 (v0.34): "scry X"; X = 0 is no scry (701.22b)
    };
    /// <summary>0.3.25: the ability kinds (and `spell`) whose effects may carry a computed amount (manifest `amount.computedOwners`).</summary>
    public static readonly string[] ComputedAmountOwners = { "activated", "spell", "triggered" };

    /// <summary>D99: fields a count read as an effect is applied takes besides CostCountFields, by MINOR (manifest `amount.effectCountFieldsSince`): never a static's
    /// count, which is an input to the layers (613.8).</summary>
    public static readonly Dictionary<string, string> EffectCountFieldsSince = new(StringComparer.Ordinal) { ["stats"] = PlayFromExile.Since };
    public static string[] CostCountFields => new[] { "anyTypes", "attacking", "controller", "historic", "notSubtypes", "notTypes", "of", "other", "subtypes", "supertypes", "token", "types" };

    /// <summary>0.3.21 (v0.16, walkthrough 2026-11-28 §1/§6): the fields of a cost modifier. With `affected` (and `appliesTo`): the
    /// static ability kind. Without: the card's self `costModifier` (W4). `amount` is an object: `mana` (part 1), or `per` /
    /// `totalManaValue` (part 2; defined so the schema shape is final, `Unimplemented` until then: selector FieldSpec with an empty
    /// Implemented list). A reduction is generic only in part 1 (manifest `costModifiers.reductionGenericOnly`).</summary>
    public static Dictionary<string, FieldSpec> CostModifierFields(bool withAffected)
    {
        var f = new Dictionary<string, FieldSpec>(StringComparer.Ordinal)
        {
            ["amount"] = new("object", true, Fields: new()
            {
                ["mana"] = new FieldSpec("mana", true) with { RequiredUnless = "totalManaValue" },
                ["per"] = new("selector", Position: "effectCount"),            // 0.3.22: implemented
                ["totalManaValue"] = new("selector", Position: "effectCount"), // 0.3.22: implemented
            }),
            ["direction"] = Enum(DslVocabulary.CostModifierDirections, true),
            ["turn"] = Enum(DslVocabulary.CostModifierTurns),
        };
        if (withAffected)
        {
            f["affected"] = Sel(CostAffected, true);
            f["appliesTo"] = Enum(DslVocabulary.CostModifierAppliesToDefined, true, DslVocabulary.CostModifierAppliesTo);
            f["keywordAbility"] = Enum(DslVocabulary.CostModifierKeywords) with { Since = "0.17" };   // 0.3.22: equip abilities only (702.6)
            f["targeting"] = Sel(CostTargets) with { Since = "0.17" };                                 // 0.3.22: an announced target matches
        }
        return f;
    }

    public object ToManifest() => new Dictionary<string, object>
    {
        ["positions"] = Positions,
        ["cardFields"] = CardFields,
        ["cardFieldsSince"] = CardFieldsSince,
        // F (CR 716): the adventure object (card field `adventure`, with layout `adventure`, since 0.13): these fields only; types
        // exactly one of `types`; subtypes exactly `subtypes`; `spell` judged as a card's spell; the card itself a nonland permanent.
        ["adventure"] = new Dictionary<string, object>
        {
            ["since"] = "0.13", ["layout"] = DslVocabulary.AdventureLayout, ["fields"] = DslVocabulary.AdventureFields,
            ["required"] = new[] { "manaCost", "name", "spell", "subtypes", "types" },
            ["types"] = new[] { "Instant", "Sorcery" }, ["subtypes"] = new[] { "Adventure" },
        },
        // D119 (CR 723): the prepare spell (card field `prepare`, with layout `prepare`): these fields only; types exactly one of `types`; `spell` judged as a card's spell; no {X} in its cost; the card
        // itself a nonland creature card.
        [Prepared.Layout] = new Dictionary<string, object>
        {
            ["since"] = Prepared.Since, ["layout"] = Prepared.Layout, ["fields"] = Prepared.Fields, ["required"] = new[] { "manaCost", "name", "spell", "types" },
            ["types"] = new[] { "Instant", "Sorcery" }, ["cardTypes"] = new[] { "Creature" }, ["notCardTypes"] = new[] { "Instant", "Land", "Sorcery" }, ["notCostSymbol"] = "{X}",
        },
        // D119: what two conditions' selectors may be beyond the selector tables: graveyardCount counts cards in your graveyard (the listed members exactly, and at most one of oneOf, a non-empty
        // array of different card types); controls never asks about cards (109.4).
        ["conditionShapes"] = new Dictionary<string, object>
        {
            [Prepared.Condition] = new Dictionary<string, object> { ["selector"] = new Dictionary<string, object> { ["of"] = "card", ["zone"] = "graveyard", ["controller"] = "you" }, ["oneOf"] = new[] { "types", "anyTypes" } },
            ["controls"] = new Dictionary<string, object> { ["notOf"] = new[] { "card" }, ["since"] = "0.6" },
        },
        // 0.3.38 (v0.27, §4, D73; 712): a transforming double-faced card: only `cardFields` at the top, `faces` two objects
        // [front, back], none holding `faceForbidden`; the back has no manaCost (712.8e). Each face is then judged as a card
        // (front: the card's id, oracleId and colorIdentity; back: id + "::back", manaCost ""). Any shape failure is Structure.
        // `faces` in `unsupportedCardKeys` means: unsupported anywhere but here.
        ["dfc"] = new Dictionary<string, object>
        {
            ["since"] = DslVocabulary.Batch3Since, ["layout"] = DslVocabulary.DfcLayout, ["cardFields"] = DslVocabulary.DfcCardFields,
            ["required"] = new[] { "faces", "id", "oracleId" }, ["faces"] = 2,
            ["faceForbidden"] = new[] { "colorIdentity", "faces", "id", "layout", "oracleId" }, ["backManaCost"] = false,
            ["backIdSuffix"] = "::back",
        },
        ["causes"] = RejectionCauses.All,
        ["subtypes"] = SubtypeTable.All,
        ["subtypeProvenance"] = SubtypeTable.Provenance,
        ["subtypeNormalize"] = new Dictionary<string, string> { ["\u2019"] = "'" }, // read every subtype with these characters replaced
        ["manaPattern"] = ManaPattern,
        // 107.3a (D96): {X} beside the other symbols, only in a card's (or an Adventure's) `manaCost` and an activated ability's mana cost (`amount`)
        ["manaPatternX"] = new Dictionary<string, object> { ["pattern"] = ManaPatternX, ["since"] = XAmounts.Since, ["where"] = new[] { "manaCost", "amount" } },
        ["xAmounts"] = XAmounts.Manifest,
        ["riderEffects"] = RiderEffects.Manifest, // D97
        // 0.3.38 (v0.27, 107.4e, D72): mana costs and mana amounts may hold hybrid symbols ({R/W}, {2/W}) from 0.27; Phyrexian
        // symbols and any other symbol are Unimplemented by name (O-45).
        ["manaPatternHybrid"] = new Dictionary<string, object> { ["pattern"] = ManaPatternHybrid, ["since"] = DslVocabulary.Batch3Since },
        // 0.3.42 (v0.28, 107.4f, D77): single-colour Phyrexian symbols, in a card's or an Adventure's manaCost and an attackCost's
        // cost only; a spell's may be paid with 2 life each (119.4), an attack cost's too. Elsewhere they stay Unimplemented.
        ["manaPatternPhyrexian"] = new Dictionary<string, object> { ["pattern"] = ManaPatternPhyrexian, ["since"] = DslVocabulary.Batch4Since,
            ["where"] = new[] { "manaCost", "attackCost.cost" } },
        // 0.3.21 (W5, 107.3a): a card or Adventure `manaCost` holding one of these symbols is Unimplemented by name.
        ["manaCostUnimplementedSymbols"] = DslVocabulary.ManaCostUnimplementedSymbols,
        // 0.3.38 (F1): in a mana cost or a mana amount, a symbol outside `manaPattern` (a hybrid symbol before manaPatternHybrid's
        // `since`, a Phyrexian symbol, any other) is Unimplemented by name; a string with no symbol at all stays a Parameter.
        ["manaSymbolUnknown"] = RejectionCauses.Unimplemented,
        // 0.3.38 (v0.27, §5): "damage to each [selector]" and "a [selector] chosen at random" at `target`: node -> ability kinds;
        // the selector has `of` permanent, `mode` each / random, and only `fields` (no shorthand word; not targeting).
        ["eachTarget"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch3Since, ["mode"] = "each", ["of"] = "permanent", ["fields"] = DamageEachFields, ["nodes"] = DamageEachNodes },
        ["randomTarget"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch3Since, ["mode"] = "random", ["of"] = "permanent", ["fields"] = DamageEachFields, ["nodes"] = RandomTargetNodes },
        // 0.3.42 (v0.28, §7): "target attacking (or blocking) creature" in an activated damage: types [Creature] and `state`, or `anyOf` of
        // one-value `state` members (Eiganjo, Desert); the target word targetCreature ANDed with the state (targetQuality).
        ["grantedManaAbility"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch4Since }, // 0.3.42 (§8): grantAbility of a mana ability (605.1a)
        ["grantedKeywordAbility"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch4Since, ["keywords"] = GrantedKeywordAbilities, ["keywordsSince"] = GrantedKeywordAbilitiesSince, ["equipNeedsAffectedSubtype"] = "Equipment", ["printedSince"] = PrintedKeywordAbilitiesSince }, // 0.3.42 (§9): "equipped creature has myriad"
        ["grantAffected"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch4Since, ["of"] = "permanent", ["mode"] = "each", ["controller"] = "you", // 0.3.42 (§8)
            ["fields"] = GrantAffectedFields, ["required"] = new[] { "subtypes" }, ["nodes"] = GrantAffectedNodes },
        // 0.3.45 (v0.29, walkthrough 2026-12-18-batch5 §3): a filtered `affected` for modifyPT, grantKeyword and grantAbility ("each other
        // Samurai creature you control"): of permanent, mode each, at least one of types/subtypes; read per characteristics read (I10, I21).
        // 0.3.45 (v0.29, §2): the static nodes whose power/toughness may hold an amount object (static position); others keep integers.
        ["staticAmountNodes"] = new Dictionary<string, object> { ["nodes"] = StaticAmountNodes, ["since"] = DslVocabulary.Batch5Since },
        ["filteredAffected"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch5Since, ["of"] = "permanent", ["mode"] = "each",
            ["fields"] = FilteredAffectedFields, ["requiredOneOf"] = new[] { "anyTypes", "subtypes", "types" }, ["nodes"] = FilteredAffectedNodes,
            ["fieldsSince"] = FilteredAffectedFieldsSince, ["states"] = FilteredAffectedStates, ["stateNodes"] = FilteredAffectedStateNodes, ["hostNodes"] = EquipmentRules.HostNodes }, // D103: sharesWithHost. E8a rows 2-3; D97
        ["selfOrAnother"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch8aSince, ["events"] = new[] { "entersBattlefield" }, ["fields"] = WatcherSourceFields.Where(f => f != "relation").ToArray() }, // E8a row 2
        // E8a row 7: the `players` a rule static takes (from `since`; before it only cantCast had the field), and for castAsThoughFlash
        // its durations and the common fields it does not take.
        ["ruleStaticPlayers"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch8aSince, ["players"] = RuleStaticPlayers,
            ["durations"] = new Dictionary<string, object> { ["castAsThoughFlash"] = new[] { "whileSourceRemains" }, [DslVocabulary.CastForManaValue] = new[] { "whileSourceRemains" }, [LegendRule.Node] = new[] { "whileSourceRemains" }, [CantBeCountered.Node] = new[] { "whileSourceRemains" }, [LibraryTop.Cast] = new[] { "whileSourceRemains" }, [GraveyardStatic.Node] = new[] { "whileSourceRemains" } }, ["without"] = RuleStaticWithout, ["spellsOf"] = "spell" },
        // D104 (704.5j): the `affected` of noLegendRule: `of`, `mode` and `controller` as given, and any of `optional`.
        ["legendRuleAffected"] = new Dictionary<string, object> { ["since"] = LegendRule.Since, ["nodes"] = new[] { LegendRule.Node }, ["of"] = "permanent", ["mode"] = "each", ["controller"] = "you", ["optional"] = LegendRule.Optional },
        ["classLevels"] = ClassLevels.Manifest, ["sagas"] = Sagas.Manifest, ["exileSelfCost"] = LibraryDepth.CostManifest, // D109 (717; 118)
        ["cardNeeds"] = LibraryTop.Manifest, // D110: a card that has this and not that is refused
        ["sneak"] = SneakField.Manifest, // D114
        ["wholeStatics"] = WholeStatics.Manifest, // D108: these nodes in exactly this form, a "$" string being a token of abilityShapes
        ["ruleStaticWhile"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch8aSince, ["nodes"] = RuleStaticWhileNodes, ["conditions"] = RuleStaticConditions },
        ["leavesGraveyard"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch9aSince, ["event"] = "leavesGraveyard", ["of"] = "card", ["zone"] = "graveyard", ["controller"] = "you", ["optional"] = new[] { "types" }, ["oneOrMore"] = true, ["orOn"] = false }, // E9a row 6
        // E9a row 8 (603.2d): a trigger's `limit` is built on this event and source only, and not on a granted ability; the rest is Unimplemented.
        ["triggerLimit"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch9aSince, ["event"] = "entersBattlefield", ["sourceOf"] = "permanent", ["orOn"] = false, ["granted"] = false,
            ["also"] = new Dictionary<string, object> { ["since"] = E9aLists.CastLimitSince, ["event"] = "castSpell", ["sourceOf"] = "spell" } }, // D105
        // E9a (702.6a): an activated ability of exactly this shape is equip written out: refused, the keyword says it.
        ["writtenOutEquip"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch9aSince, ["timing"] = "sorcery", ["node"] = "attach", ["attachment"] = "self",
            ["to"] = new Dictionary<string, object> { ["mode"] = "target", ["of"] = "permanent", ["controller"] = "you", ["type"] = "Creature" } },
        ["equipStatics"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch9aSince, ["players"] = "you", ["whiles"] = E9aLists.EquipWhiles, ["durations"] = new[] { "whileSourceRemains", "asLongAs" } }, // E9a: `while` whole ("" = none, with whileSourceRemains)
        ["alternativeCost"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch9aSince, ["mana"] = "{0}", ["if"] = new Dictionary<string, object> { ["condition"] = "controlsCommander" } }, // E9a
        ["playerAffected"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch4Since, ["of"] = "player", ["controller"] = "you", // 0.3.42 (§8): a rule static's "you"
            ["fields"] = PlayerAffectedFields, ["nodes"] = PlayerAffectedNodes },
        // 0.3.42 (v0.28, §10; 603.12): Thorin's attach-then-reflexive pair, the one shape of node `reflexive` (IsAttachThenReflexiveShape).
        ["attachThenReflexive"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch4Since, ["kinds"] = new[] { "triggered" },
            ["attachment"] = new Dictionary<string, object> { ["of"] = "permanent", ["mode"] = "target", ["controller"] = "you", ["fields"] = ReflexiveAttachmentFields, ["quantity"] = new[] { "upTo" } },
            ["to"] = "triggerTarget", ["when"] = ReflexiveWhen, ["atLeast"] = 1,
            ["damage"] = new Dictionary<string, object> { ["source"] = new Dictionary<string, object> { ["of"] = "permanent", ["ref"] = "triggerObject" },
                ["amount"] = new Dictionary<string, object> { ["kind"] = "statOf", ["stat"] = "power", ["of"] = "triggerObject" },
                ["target"] = new Dictionary<string, object> { ["of"] = "permanent", ["mode"] = "target", ["fields"] = ReflexiveDamageTargetFields, ["quantity"] = new Dictionary<string, object> { ["kind"] = "upTo", ["n"] = 1 } } } },
        ["combatTarget"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch4Since, ["mode"] = "target", ["of"] = "permanent", ["types"] = new[] { "Creature" },
            ["fields"] = new[] { "anyOf", "mode", "of", "state", "types" }, ["states"] = CombatStates, ["nodes"] = CombatTargetNodes },
        // 0.3.21 (W4): the card's self `costModifier` (since 0.16): these fields; the same rules as the ability kind's.
        ["selfCostModifier"] = new Dictionary<string, object> { ["since"] = "0.16", ["fields"] = CostModifierFields(withAffected: false) },
        ["costModifier"] = new Dictionary<string, object>
        {
            ["reductionGenericOnly"] = DslVocabulary.CostReductionGenericOnly,
            // 0.3.22: a counted amount's selector: `of` permanent and only these fields (others Unimplemented); `mana` with `per`,
            // never with `totalManaValue`, and not both counts (Parameter).
            ["countFields"] = CostCountFields, ["countOf"] = "permanent",
            // E9a (v0.40): `per` cards in your graveyard, on a card's own modifier only (Cyan); `historic: true` at totalManaValue only (700.6).
            ["graveyardCount"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch9aSince, ["at"] = "per", ["owner"] = "card", ["of"] = "card", ["zone"] = "graveyard", ["controller"] = "you", ["optional"] = new[] { "types" } },
            ["historic"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch9aSince, ["field"] = "historic", ["at"] = "totalManaValue", ["value"] = true },
            // 0.3.22: the ability-level self modifier (W4): `abilities[i].costModifier` on an activated ability, since 0.17.
            ["abilitySelfSince"] = "0.17", ["keywordSelfSince"] = Monarch.Since, // D112: an equip keyword's own
            // 0.3.22 (ruling 11dcff7): what no v0.17 selector can say; a card needing it is not expressible (the compiler emits no modifier).
            ["notExpressible"] = Array.Empty<string>(),
        },
        // 0.3.22 (ruling 11dcff7 P1): printed colours = card field `colors` (colour indicator, 204, since 0.17) when present, else the
        // coloured mana symbols of the mana cost (202.2a; none = colourless, 202.2b). `colorIdentity` is identity only (903.4).
        ["printedColors"] = new Dictionary<string, object>
        {
            ["from"] = new[] { "colors", "manaCost" }, ["colorsSince"] = "0.17",
            ["approximations"] = new[] { "abilities that set colour (devoid, 702.114) are not modelled" },
        },
        ["selector"] = new Dictionary<string, object>
        {
            ["fields"] = SelectorFields.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => (object)new Dictionary<string, object?>
            {
                ["type"] = k.Value.Type, ["values"] = k.Value.Type is "enum" or "enumlist" && k.Key is not ("subtypes" or "notSubtypes") ? k.Value.Values : null,
                ["valuesFrom"] = k.Key is "subtypes" or "notSubtypes" ? "subtypes" : null,
                ["positions"] = k.Value.Positions, ["sub"] = k.Value.Sub,
            }.Concat(k.Value.Since != null ? new[] { new KeyValuePair<string, object?>("since", k.Value.Since) } : Array.Empty<KeyValuePair<string, object?>>())
             .Concat(k.Value.PositionsSince != null // 0.3.28: a position this field joined later (Position before it)
                 ? new[] { new KeyValuePair<string, object?>("positionsSince", k.Value.PositionsSince.OrderBy(x => x.Key, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.Value)) }
                 : Array.Empty<KeyValuePair<string, object?>>())
             .Concat(k.Value.ValuesSince != null // 0.3.37: an enum value from a later MINOR (Vocabulary before it)
                 ? new[] { new KeyValuePair<string, object?>("valuesSince", k.Value.ValuesSince.OrderBy(x => x.Key, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.Value)) }
                 : Array.Empty<KeyValuePair<string, object?>>())
             .ToDictionary(x => x.Key, x => x.Value)),
            // 0.3.38 (v0.27, §2.6): a `{"chosen": kind}` entry in these list fields is the value the source chose as it entered
            // (614.1c); implemented at `positions` only (Unimplemented elsewhere; Parameter for another kind; Vocabulary before `since`).
            ["chosen"] = new Dictionary<string, object>
            {
                ["since"] = DslVocabulary.Batch3Since, ["fields"] = ChosenRefFields, ["positions"] = new[] { CostAffected },
                ["positionsSince"] = ChosenPositionsSince, ["triggerSourceOf"] = "spell", // batch 7b
                ["needsChoice"] = true, // 0.3.57 (607.2d), at every version: refused (Constraint) unless its own effect list chooses the kind earlier, or the card does as it enters
            },
            ["nestedPositions"] = NestedSelectorPositions, // 0.3.37 (v0.26): positions whose selectors need no `of`/`self` (attachedBy, anyOf members, trigger `by`)
            ["shorthands"] = Shorthands,
            // 0.3.38 (ruling 41a321a Q6, D73): words kept only so an older file keeps loading (I13); each lowers to the general selector
            // in `shorthands` (the `each` form), which a new file should write instead. Position -> words.
            ["aliases"] = new Dictionary<string, string[]> { ["target"] = AliasShorthands },
            // AE: shorthand rows a v0.1-v0.5 file can't use (lowering skips them); position -> words.
            ["v06OnlyShorthands"] = V06OnlyShorthands.GroupBy(x => x.Position).OrderBy(g => g.Key, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Select(x => x.Word).OrderBy(w => w, StringComparer.Ordinal).ToArray()),
        },
        // 0.3.25 (v0.18): the effect slots a computed amount (any kind but fixed) is implemented in, and the ability kinds whose
        // effects may carry one; `statOf` `of: target` needs a targeted effect in the same spell or ability (Constraint).
        ["amount"] = new Dictionary<string, object> { ["kinds"] = AmountKinds, ["computedSlots"] = ComputedAmountSlots, ["effectCountFieldsSince"] = EffectCountFieldsSince, ["computedOwners"] = ComputedAmountOwners },
        ["costs"] = new Dictionary<string, object> { ["kinds"] = CostKinds },
        ["conditions"] = new Dictionary<string, object> { ["kinds"] = ConditionKinds },
        ["abilityKinds"] = AbilityKinds,
        ["effects"] = EffectNodes,
        ["staticNodes"] = StaticNodes,
        ["triggerShapes"] = TriggerShapes,
        ["targetWordsSince"] = DslVocabulary.TargetWordsSince.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => k.Value), // 0.3.47 (v0.31): a target word -> first schema MINOR
        ["triggerShapesSince"] = DslVocabulary.TriggerShapesSince.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => k.Value), // 0.3.30: (node.word) -> first schema MINOR
        ["activatedTargets"] = ActivatedTargets,
        ["keywordExpansions"] = KeywordExpansions,
        ["constraints"] = Constraints,
        ["unimplementedSubtypes"] = UnimplementedSubtypes.OrderBy(s => s, StringComparer.Ordinal).ToArray(),
        ["attachOnlyTo"] = EquipmentRules.Manifest, ["planeswalkers"] = Planeswalkers.Manifest, // D103, D107
        ["subtypesImplementedSince"] = AuraRules.SubtypesSince, ["enchant"] = AuraRules.Manifest, // D98
        ["watcherSource"] = new Dictionary<string, object> { ["events"] = WatcherEvents, ["of"] = "permanent", ["fields"] = WatcherSourceFields,
            ["fieldsSince"] = WatcherSourceFieldsSince }, // 0.3.37: fields from a later MINOR
        // 0.3.42 (v0.28, §1.6): dealsDamage's source "a source you control" needs no word: `of` any, only these fields, with amountAtLeast.
        ["amountSource"] = new Dictionary<string, object> { ["event"] = "dealsDamage", ["of"] = "any", ["fields"] = AmountSourceFields, ["since"] = DslVocabulary.Batch4Since },
        // 0.3.45 (C4 review, Torbran): a damage replacement's `replaces.source` (609.7, "a red source you control"): the fields the loader
        // reads there (DamageSourceFields; colors since 0.28). amountSource stays the dealsDamage watcher's, which reads controller only.
        ["replacementSource"] = new Dictionary<string, object> { ["event"] = "damage", ["position"] = "replaces.source", ["of"] = "any", ["fields"] = DslVocabulary.DamageSourceFields.OrderBy(f => f, StringComparer.Ordinal).ToArray(), ["since"] = DslVocabulary.Batch4Since },
        // 0.3.37 (v0.26, §2.1, 601.2i): castSpell's source needs no word: `of` spell and only these fields, read from the spell as cast.
        ["castSource"] = new Dictionary<string, object> { ["event"] = "castSpell", ["of"] = "spell", ["fields"] = CastSourceFields, ["since"] = DslVocabulary.Batch2Since },
        // 0.3.37 (v0.26, §5.1, closes O-30): in a triggered ability, these nodes' `target` may be a chosen target of any controller, or a
        // player (`of` any = "any target", 115.4), with `mode` target and only these fields; chosen as the trigger is put on the stack
        // (603.3d) and checked again on resolution (608.2b).
        ["triggerTargetAny"] = new Dictionary<string, object> { ["nodes"] = TriggerTargetAnyNodes, ["of"] = new[] { "any", "permanent", "player" }, ["mode"] = "target",
            ["fields"] = TriggerTargetAnyFields, ["since"] = DslVocabulary.Batch2Since },
        // 0.3.37 (v0.26): a counter kind implemented only in these ability kinds (hone: triggered, 122.1j); others take every kind implemented.
        ["effectSlotKinds"] = EffectSlotKinds, // 0.3.37
        ["namedCounters"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch7bSince, ["pattern"] = NamedCounters.Pattern, ["ruled"] = NamedCounters.Ruled, ["kinds"] = NamedCounterKinds }, // batch 7b (122.1)
        ["modes"] = ModesShape.Manifest, ["castWays"] = CastWaysShape.Manifest, ["replacementFields"] = ReplacementFields,
        ["abilityShapes"] = AbilityShapes.Manifest, ["eventReferences"] = EventReferences.Manifest, ["triggerAddManaNot"] = EventReferences.TriggerAddManaNot, // E10
        ["destroyGroup"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch9bSince, ["fields"] = DslVocabulary.DestroyGroupFields, ["kinds"] = new[] { "triggered" }, ["amount"] = "destroyedThisWay" }, // E9b (701.8)
        ["perOpponentTarget"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch9bSince, ["node"] = "tap", ["kinds"] = new[] { "triggered" }, ["target"] = PerOpponentTarget }, // E9b (603.3d)
        ["counterThenExile"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch9bSince, ["kinds"] = new[] { "triggered" }, ["trigger"] = CounterThenExileTrigger, ["effects"] = CounterThenExile }, // E9b (603.12)
        ["playerSacrifice"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch9bSince, ["node"] = "sacrifice", ["kinds"] = new[] { "triggered" }, ["target"] = PlayerSacrificeTarget }, // E9b (701.21a)
        ["removeKeywordGroup"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch7bSince, ["fields"] = DslVocabulary.SpellGroupFields, ["kinds"] = new[] { "activated" } }, // batch 7b (611.2c)
        ["counterKindsImplemented"] = CounterKindKinds.ToDictionary(k => k.Key, k => (object)new Dictionary<string, object> { ["kinds"] = k.Value, ["since"] = DslVocabulary.Batch2Since }),
        // 0.3.37 (batch 2 ruling 6233943, B1): the static fields every static node takes (they are not node parameters, so they are
        // never in `staticNodes.<node>.allowed`): `zone` (v0.25, Anger) works with every node.
        ["staticCommonFields"] = StaticCommonFields,
        // 0.3.37 (B1): the only multi-effect triggered shapes (abilityKinds.triggered.implementedEffects stays 1 for everything else):
        // each sequence of nodes, from its schema MINOR. attach,grantKeyword = Celestial Armor's "attach it to target creature you
        // control; that creature gains ..." (the attach's `to` is a triggerTarget chosen target, the grant's target `ref` chosenTarget).
        ["triggerEffectSequences"] = TriggerEffectSequences,
        // 0.3.37 (B1): a triggered effect whose target is a group ("Samurai creatures you control get +1/+1 until end of turn"): a
        // selector with `of` and `mode` as given and only the listed fields, implemented for the listed nodes from their MINOR; the
        // set is locked at resolution (611.2c).
        ["triggerGroups"] = new Dictionary<string, object> { ["of"] = "permanent", ["mode"] = "each", ["fields"] = TriggerGroupFields, ["nodes"] = TriggerGroupNodes },
        // 0.3.28 (v0.21, 603.3d): a triggered ability's chosen target needs no word: at these positions, in these ability kinds, a
        // selector with `of` and `mode` as given, `controller` "you", and only the listed fields (walkthrough 2026-12-03 §B).
        ["triggerTarget"] = new Dictionary<string, object> { ["positions"] = new[] { "attachment" }, ["kinds"] = new[] { "triggered" }, ["of"] = "permanent",
            ["mode"] = "target", ["controller"] = "you", ["fields"] = TriggerTargetFields, ["since"] = DslVocabulary.TriggerTargetSince,
            // In those kinds, these nodes are implemented only when the named slot holds such a chosen target (else Unimplemented).
            ["implements"] = TriggerTargetImplements,
            // 0.3.35 (ruling deb93ed-card-pool, 301.5b, 701.3a): or when this other slot holds the chosen target and the named slot
            // holds the given selector ("attach this Equipment to target creature you control": attachment {self: true}, `to` the target).
            // `since` is the ENGINE version (no schema change: `to` was already a selector).
            ["implementsAlso"] = TriggerTargetImplementsAlso.ToDictionary(k => k.Key, k => (object)new Dictionary<string, object>
                { ["slot"] = k.Value.Slot, ["with"] = new Dictionary<string, object> { [k.Value.WithSlot] = new Dictionary<string, object> { ["self"] = true } }, ["since"] = "0.3.35" }),
            // 0.3.42 (v0.28, §6; 601.3): a chosen card in your graveyard (Norika): at `target` of the listed nodes, a selector with
            // these exact values and only the listed fields (stats excluded: a card's view outside the battlefield has none here).
            ["graveyardCard"] = new Dictionary<string, object> { ["of"] = "card", ["mode"] = "target", ["controller"] = "you", ["zone"] = "graveyard",
                ["fields"] = GraveyardCardTargetFields, ["nodes"] = new[] { "castFromGraveyard" }, ["since"] = DslVocabulary.Batch4Since } },
        // 0.3.29 (v0.22): "you may" / "if you do" effect flags: the kinds implementing each, and the ordering constraint's name
        // (an `ifYouDid` effect needs an earlier `optional` effect in the same ability's `effects`).
        ["optionalEffects"] = new Dictionary<string, object> { ["flags"] = new[] { "ifYouDid", "optional" }, ["since"] = DslVocabulary.OptionalSince,
            ["kinds"] = OptionalKinds.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => (object)k.Value),
            ["constraint"] = IfYouDidConstraint,
            // 0.3.46 (v0.30, INT-49, D81): from v0.30 `ifYouDidNot` too, and the kinds below; a spell's flags only inside an effect list.
            ["kindsSince"] = new Dictionary<string, object> { [DslVocabulary.Batch5bSince] = OptionalKindsBatch5b.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => (object)k.Value) },
            ["flagsSince"] = new Dictionary<string, object> { ["ifYouDidNot"] = DslVocabulary.Batch5bSince } },
        // 0.3.46 (v0.30): dealsDamage's recipient "a player or planeswalker" (The Reaver Cleaver), at position damageRecipient.
        ["playerOrPlaneswalker"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch5bSince, ["position"] = "damageRecipient",
            ["selector"] = System.Text.Json.Nodes.JsonNode.Parse(PlayerOrPlaneswalker)! },
        // 0.3.46 (v0.30, D81; 608.2c): a spell's or triggered ability's list of effects (node.target word), run in order.
        // 0.3.53 (v0.36, E7a, D87)
        ["triggerListTarget"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch7aSince, ["word"] = "target", ["listNodes"] = TriggerListTargetNodes, ["singleNodes"] = TriggerSingleTargetNodes,
            ["mode"] = "target", ["fields"] = TriggerTargetAnyFields, ["of"] = new[] { "permanent" }, ["damageOf"] = new[] { "any", "permanent", "player" }, ["maxPerList"] = 1,
            ["listCounterKinds"] = new[] { "p1p1" }, ["listDurations"] = new[] { "untilEndOfTurn" }, ["listDamageSource"] = false, ["listEventAmount"] = false },
        ["attachTriggerObject"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch7aSince, ["kinds"] = new[] { "triggered" }, ["slots"] = new[] { "attachment", "to" },
            ["with"] = new Dictionary<string, object> { ["attachment"] = "to is a chosen target permanent (triggerTargetAny)", ["to"] = "attachment is self" } },
        ["describedTargets"] = DescribedTargets.Manifest(), // D127
        ["composedEffects"] = ComposedEffects.Manifest(), // D132
        ["describedGroups"] = DescribedGroups.Manifest(), // D133
        ["cardSupertypesSince"] = DslVocabulary.CardSupertypesSince, // 205.4g
        ["qualifiedTarget"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch7aSince, ["kinds"] = new[] { "activated" }, ["nodes"] = QualifiedTargetNodes, ["of"] = "permanent", ["mode"] = "target",
            ["types"] = new[] { "Creature" }, ["fields"] = QualifiedTargetFields },
        ["activatedGroups"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch7aSince, ["nodes"] = ActivatedGroupNodes, ["of"] = "permanent", ["mode"] = "each", ["fields"] = TriggerGroupFields },
        ["effectLists"] = new Dictionary<string, object> { ["searchTargets"] = DslVocabulary.SearchControllerTargets, ["since"] = DslVocabulary.Batch5bSince, ["maxEffects"] = DslVocabulary.EffectListLengthsSince.Keys.Max(), ["maxTargeted"] = 1,
            ["shapes"] = DslVocabulary.EffectListShapes.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => (object)k.Value),
            ["spellTargets"] = DslVocabulary.EffectListSpellTargets.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => (object)k.Value),
            ["shapesSince"] = DslVocabulary.EffectListShapesSince.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => (object)k.Value), // 0.3.48 (v0.32)
            // 0.3.51 (v0.35, E6b): the accepted list lengths by MINOR; a one-effect spell of these shapes is a list of one; from sameTargetSince
            // several effects may name the spell's one target (each names the spell's `targets` word, spellTargets).
            ["lengthsSince"] = DslVocabulary.EffectListLengthsSince.OrderBy(k => k.Key).ToDictionary(k => k.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), k => (object)k.Value),
            ["singles"] = DslVocabulary.EffectListSingles.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => (object)k.Value),
            ["singlesSince"] = DslVocabulary.Batch6bSince, ["sameTargetSince"] = DslVocabulary.EffectListSameTargetSince },
        // 0.3.51 (v0.35, E6b; 611.2c): a spell's pump / grantKeyword / untap on a group: `target` {of: permanent, mode: each} with only these
        // fields (a word that names such a set, e.g. creaturesYouControl, is the same group); list word "group". The set is read once.
        // E8b (608.2c-d, 702.16a): `choose` (word "you", in an effect list) asks its `choice`; a later effect of the list reads the answer as
        // {"chosen": kind}; a reference without an earlier `choose` of its kind, or a kind chosen twice, is not implemented. An effect grants
        // `keyword` with `from` only in a list, from the one chosen colour.
        // `lookTop` (word "you"; triggered): takes at most `maxTake` cards of {of: card, ...}; a `rest` of restsOneCard needs count 1. Its filter
        // alone may read the source's entry choice ({"chosen": kind} with no earlier `choose`, 607.2d). A chosen word in a `mode: target` selector: no.
        ["lookTop"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch8bSince, ["node"] = "lookTop", ["word"] = "you", ["maxTake"] = 1,
            ["of"] = "card", ["restsOneCard"] = new[] { "top", "topOrGraveyard" }, ["entryChoiceKinds"] = new[] { "triggered" } },
        // `pay` (word "you"; triggered lists): only with `optional`, only a cost matching `pattern`, at most `maxPerList` in a list.
        ["resolutionPayment"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch8bSince, ["node"] = "pay", ["field"] = "mana", ["word"] = "you",
            ["needs"] = "optional", ["pattern"] = E8bLists.PayPattern, ["maxPerList"] = 1 },
        // `reflexive` in a list ("when you do", 603.12; word "you"): after a payment in the same list, exactly this `when` and one ability effect.
        ["whenPaid"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch8bSince, ["node"] = "reflexive", ["word"] = "you", ["after"] = "pay", ["when"] = "paid",
            ["effect"] = new Dictionary<string, object> { ["node"] = "attach", ["attachment"] = "self", ["to"] = "triggerObject" } },
        // D105 (603.12): `reflexive` in a list after a token was made: exactly `whole`, right after a createToken of `count` with this `subtype`.
        ["whenCreated"] = AttachCreated.Manifest,
        // `castFree` (word "you"): only with `optional`; `manaValue` and `compare` together or not at all; at most `maxPerList` in a list.
        [CastFree.Node] = CastFree.Manifest,
        // `delayed` (word "you"; triggered lists): after an exileTop in the same list, exactly these fields: at your next end step, `times` damage to each opponent for each
        // card that exileTop took and that is still exiled (603.7a, 400.7).
        ["delayedAfterExile"] = new Dictionary<string, object> { ["since"] = PlayFromExile.Since, ["node"] = PlayFromExile.DelayedNode, ["word"] = "you", ["after"] = PlayFromExile.Node,
            ["effect"] = new Dictionary<string, object> { ["node"] = "damage", ["amountKind"] = "stillExiled", ["target"] = new Dictionary<string, string> { ["of"] = "player", ["mode"] = "each", ["controller"] = "opponent" } } },
        // moveZone of `count` cards the controller chooses from their hand to the top of their library, in any order (401.4): exactly these fields.
        ["putBack"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch8bSince, ["kinds"] = new[] { "activated" }, ["node"] = "moveZone", ["destination"] = "libraryTop", ["maxCount"] = E8bLists.MaxPutBack,
            ["target"] = new Dictionary<string, object> { ["of"] = "card", ["zone"] = "hand", ["mode"] = "chosen", ["controller"] = "you" } },
        ["resolutionChoice"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch8bSince, ["node"] = "choose", ["field"] = "choice", ["word"] = "you",
            ["notAlsoOnEntry"] = true, // a card that chooses the kind as it enters (instead `choose`) can't choose it again in a list
            ["grant"] = new Dictionary<string, object> { ["node"] = "grantKeyword", ["keyword"] = "protection", ["param"] = "from" } },
        ["spellGroups"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch6bSince, ["of"] = "permanent", ["mode"] = "each",
            ["fields"] = DslVocabulary.SpellGroupFields, ["nodes"] = DslVocabulary.SpellGroupNodes, ["word"] = "group" },
        // 0.3.51 (v0.35, E6b; 608.2c): an effect's `if`, in effect lists of these kinds only. `is`: `of` and `selector` (and nothing of
        // compare); `compare`: `left`, `op`, `right` (and nothing of is). `of: target` needs spell targets (or a targeted list effect).
        ["effectIf"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch6bSince, ["kinds"] = new[] { "spell", "triggered" }, ["listOnly"] = true,
            ["conditions"] = new Dictionary<string, object>
            {
                ["is"] = new Dictionary<string, object> { ["required"] = new[] { "of", "selector" }, ["forbidden"] = new[] { "left", "op", "right" }, ["needsSpellTargets"] = true },
                ["compare"] = new Dictionary<string, object> { ["required"] = new[] { "left", "op", "right" }, ["forbidden"] = new[] { "of", "selector" } },
            } },
        // 0.3.51 (v0.35, E6b, D86; 706.3a-b): rollDice `results` in these kinds: rows {min, max (absent = "N+"), effects}; rows don't overlap,
        // max >= min, a row's min <= sides and its max (if any) <= sides; count 1 only; a row's effects are untargeted list shapes of the
        // ability's kind (at most maxRowEffects), with no rollDice and no flag but `optional`; the effect after a table takes no
        // ifYouDid / ifYouDidNot. Amount kind diceResult needs an earlier rollDice (count 1) in the same effects or the roll whose row holds it.
        ["diceResults"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch6bSince, ["kinds"] = new[] { "spell", "triggered" },
            ["maxRowEffects"] = DslVocabulary.EffectListLengthsSince.Keys.Max(), ["rowFlags"] = new[] { "optional" }, ["amount"] = "diceResult",
            ["maxDice"] = 1, ["rowTargets"] = "none", ["afterTableForbids"] = new[] { "ifYouDid", "ifYouDidNot" } },
        // 0.3.48 (v0.32, D83; 601.2b, 601.2h, 118.8): a spell's additional costs: one `discard` (`count`, no selector); chosen after the
        // targets and paid with the mana; the card being cast is never one of them (601.2a).
        ["spellAdditionalCosts"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch6a2Since, ["costs"] = new[] { "discard" }, ["max"] = 1,
            ["fields"] = new[] { "count" } },
        // 0.3.48 (v0.32, D83; 608.2c): "return a [selector] to its owner's hand" with no target: `mode: chosen` over permanents, chosen as
        // the ability resolves (one, asked only when more than one matches); triggered moveZone, destination hand.
        ["chosenObjects"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch6a2Since, ["mode"] = "chosen", ["of"] = "permanent",
            ["fields"] = DamageEachFields, ["nodes"] = ChosenObjectNodes, ["destinations"] = new[] { "hand" } },
        // 0.3.49 (v0.33, D84; walkthrough 2026-12-18-batch6a-part2 §4, ruling ENGINE-2026-12-18-batch6a-part3): zone returns.
        ["zoneReturns"] = ZoneReturnsManifest(),
        // H1 (0.3.15, ruling 2b38e8b Q4): every basic land type gives a land its intrinsic mana ability (305.6) at every stamp, so the
        // compiler emits no ability for it; a spelled-out copy in the legacy land shape is folded, never doubled. The engine's table (I12).
        ["intrinsicLandMana"] = new Dictionary<string, object>
        {
            ["rule"] = "305.6",
            ["basicLandTypes"] = EffectHooks.BasicLandMana.ToDictionary(b => b.Type, b => b.Color switch
                { ManaColor.White => "W", ManaColor.Blue => "U", ManaColor.Black => "B", ManaColor.Red => "R", _ => "G" }),
            ["abilitiesPerType"] = 1,
            ["foldsSpelledOut"] = true,
        },
        // 0.3.33 (ruling 5d9d7e3, CR 300.2): a card's `types` may be any non-empty set of `combinable` (Artifact
        // Creature, Artifact Land, Land Creature, ...); each `alone` type only by itself. `since` is the ENGINE version (no schema
        // change: `types` was already a list). Not covered: Kindred (308.1), createToken types (implLen 1), 205.1a's set form.
        ["cardTypeSets"] = new Dictionary<string, object>
        {
            ["combinable"] = DslVocabulary.CombinableCardTypes.OrderBy(s => s, StringComparer.Ordinal).ToArray(),
            ["alone"] = DslVocabulary.AloneCardTypes.OrderBy(s => s, StringComparer.Ordinal).ToArray(),
            ["since"] = "0.3.33",
        },
    };

    /// <summary>E1 (walkthrough 2026-11-20-e §3.4): trigger events whose source may be a selector over permanents other than the
    /// ability's own source (manifest `watcherSource.events`). At position triggerSource a selector with `of: "permanent"` and only
    /// these fields is implemented even though it reduces to no shorthand word (manifest `watcherSource.fields`).</summary>
    public static readonly string[] WatcherEvents = { "attacks", "attacksUnblocked", "becomesBlocked", "becomesTapped", "becomesTarget", "blocks", "castSpell", "dealsDamage", "dies", "entersBattlefield", "isDealtDamage", "leavesBattlefield", "leavesGraveyard" }; // E9a: + leavesGraveyard // 0.3.37: + becomesTapped, becomesTarget, castSpell (v0.26 files: TriggerEventsSince) // E2: + attacks, dealsDamage; 0.3.26: + blocks, becomesBlocked, isDealtDamage
    /// <summary>0.3.37 (B1): static fields that are not node parameters (manifest `staticCommonFields`).</summary>
    public static readonly string[] StaticCommonFields = { "affected", "duration", "while", "zone" };
    /// <summary>0.3.37 (B1): multi-effect triggered shapes, node sequence -> first MINOR (manifest `triggerEffectSequences`).</summary>
    public static readonly Dictionary<string, object>[] TriggerEffectSequences =
        { new() { ["effects"] = new[] { "attach", "grantKeyword" }, ["since"] = DslVocabulary.Batch1Since },
          new() { ["effects"] = new[] { "untap", "additionalCombatPhase" }, ["since"] = DslVocabulary.Batch4Since } }; // 0.3.42: Genji Glove (was checker-only)
    /// <summary>0.3.37 (B1): a triggered group target's fields (IsGroupPumpShape) and the nodes taking one (manifest `triggerGroups`).</summary>
    public static readonly string[] TriggerGroupFields = { "controller", "mode", "of", "other", "subtypes", "types" };
    public static readonly Dictionary<string, string> TriggerGroupNodes = new(StringComparer.Ordinal) { ["addCounters"] = DslVocabulary.Batch2Since, ["pump"] = DslVocabulary.Batch1Since };
    /// <summary>0.3.37 (v0.26): watcher source fields from a later MINOR (manifest `watcherSource.fieldsSince`).</summary>
    public static readonly Dictionary<string, string> WatcherSourceFieldsSince = new(StringComparer.Ordinal)
        { ["anySubtypes"] = DslVocabulary.Batch2Since, ["anyTypes"] = DslVocabulary.Batch2Since, ["attachedBy"] = DslVocabulary.Batch2Since, ["stats"] = DslVocabulary.Batch2Since,
          ["anyKeywords"] = DslVocabulary.Batch3Since, ["notKeywords"] = DslVocabulary.Batch3Since }; // 0.3.38 (v0.27, §5): attacks watchers only (the loader names the rest)
    /// <summary>0.3.37 (v0.26, §2.1): castSpell's source: a selector over the spell as cast (manifest `castSource`).</summary>
    public static readonly string[] CastSourceFields = { "anySubtypes", "anyTypes", "colors", "controller", "historic", "notTypes", "of", "subtypes", "supertypes", "types" };
    /// <summary>0.3.37 (v0.26, §5.1, O-30): a chosen target for these triggered nodes' `target` slot: `of` any/permanent/player, `mode`
    /// target, any controller, only these fields (manifest `triggerTargetAny`).</summary>
    public static readonly string[] TriggerTargetAnyFields = { "anyOf", "anySubtypes", "anyTypes", "attachedBy", "controller", "mode", "notSubtypes", "notTypes", "of", "other", "stats", "subtypes", "supertypes", "types" };
    public static readonly string[] TriggerTargetAnyNodes = { "addCounters", "damage" };
    /// <summary>0.3.38 (ruling 41a321a Q6): target words that are aliases of the general `each` selector they lower to (manifest `selector.aliases`).</summary>
    public static readonly string[] AliasShorthands = { "eachCreatureOpponentsControl" };
    /// <summary>0.3.38 (v0.27, §2.6): the list fields that may hold a `{"chosen": kind}` entry, and the kind each takes.</summary>
    public static readonly Dictionary<string, string> ChosenRefFields = new(StringComparer.Ordinal)
    { ["anyColors"] = "color", ["anySubtypes"] = "creatureType", ["colors"] = "color", ["subtypes"] = "creatureType" };
    /// <summary>Batch 7b (607.2d): positions a chosen reference joined later: a static's affected group and a castSpell source (`of: spell`).</summary>
    public static readonly Dictionary<string, string> ChosenPositionsSince = new(StringComparer.Ordinal)
    { ["staticAffected"] = DslVocabulary.Batch7bSince, ["triggerSource"] = DslVocabulary.Batch7bSince, ["target"] = DslVocabulary.Batch8bSince, ["effectCount"] = DslVocabulary.Batch8bSince, ["looked"] = DslVocabulary.Batch8bSince }; // E8b: target, effectCount (an effect list's `choose`)
    /// <summary>Batch 7b: ability kinds that put a named counter (manifest `namedCounters`).</summary>
    public static readonly string[] NamedCounterKinds = { "triggered" };
    /// <summary>0.3.37 (v0.26): positions of nested selectors: they read the outer selector's object (anyOf), its attachments
    /// (attachedBy) or the spell or ability's controller (trigger `by`), so they carry no `of`/`self` (manifest selector.nestedPositions).</summary>
    public static readonly string[] NestedSelectorPositions = { "anyOfMember", "attachedBy", "triggerBy", "spellSpent", "couldProduce", "abilitySource", "revealCard", "entryAffected", "copySource" }; // 0.3.38: the v0.27 positions
    /// <summary>0.3.37: counter kinds implemented only in some ability kinds (manifest `counterKindsImplemented`).</summary>
    /// <summary>0.3.37: effect slots implemented only in some ability kinds (manifest `effectSlotKinds`): damage `source` (triggered).</summary>
    public static readonly Dictionary<string, Dictionary<string, string[]>> EffectSlotKinds = new(StringComparer.Ordinal)
        { ["damage"] = new(StringComparer.Ordinal) { ["source"] = new[] { "triggered" } } };
    public static readonly Dictionary<string, string[]> CounterKindKinds = new(StringComparer.Ordinal) { ["hone"] = new[] { "triggered" } };
    public static bool IsCastSourceShape(System.Text.Json.JsonElement s)
        => s.ValueKind == System.Text.Json.JsonValueKind.Object
           && s.TryGetProperty("of", out var of) && of.ValueKind == System.Text.Json.JsonValueKind.String && of.GetString() == "spell"
           && s.EnumerateObject().All(p => CastSourceFields.Contains(p.Name, StringComparer.Ordinal));
    public static bool IsTriggerTargetAnyShape(System.Text.Json.JsonElement s)
        => s.ValueKind == System.Text.Json.JsonValueKind.Object
           && s.TryGetProperty("of", out var of) && of.ValueKind == System.Text.Json.JsonValueKind.String && of.GetString() is "any" or "permanent" or "player"
           && s.TryGetProperty("mode", out var md) && md.ValueKind == System.Text.Json.JsonValueKind.String && md.GetString() == "target"
           && s.EnumerateObject().All(p => TriggerTargetAnyFields.Contains(p.Name, StringComparer.Ordinal));
    // 0.3.53 (v0.36, ruling ENGINE-2026-12-23-e7a, D87): one chosen target in a triggered ability (603.3d), for every node below, any controller.
    /// <summary>The nodes that take a chosen target in a triggered effect list (list word "target"; manifest `triggerListTarget`), and those that
    /// take one as the ability's one effect through the same runner.</summary>
    public static readonly string[] TriggerListTargetNodes = { "addCounters", "damage", "grantKeyword", "pump", "tap" };
    public static readonly string[] TriggerSingleTargetNodes = { "grantKeyword", "pump", "tap" };
    /// <summary>The chosen-target selector of a triggered effect's `target`: a TriggerTargetAny shape as it stands, or the shape a target word
    /// (reduced input) stands for; null = not a chosen target.</summary>
    public static string? TriggerTargetSpecOf(System.Text.Json.JsonElement t)
    {
        if (t.ValueKind == System.Text.Json.JsonValueKind.Object) return IsTriggerTargetAnyShape(t) ? t.GetRawText() : null;
        if (t.ValueKind != System.Text.Json.JsonValueKind.String || !Default.Shorthands["target"].TryGetValue(t.GetString()!, out var sh)) return null;
        using var d = System.Text.Json.JsonDocument.Parse(sh);
        return IsTriggerTargetAnyShape(d.RootElement) ? sh : null;
    }
    /// <summary>The one chosen target's selector of a triggered effect list (the first listed effect that has one); null = none.</summary>
    public static string? TriggerListTargetSpec(System.Text.Json.JsonElement effects)
        => effects.EnumerateArray().Where(e => e.TryGetProperty("node", out var n) && n.ValueKind == System.Text.Json.JsonValueKind.String && TriggerListTargetNodes.Contains(n.GetString()!)
                && e.TryGetProperty("target", out _)).Select(e => TriggerTargetSpecOf(e.GetProperty("target"))).FirstOrDefault(s => s != null);
    /// <summary>What a listed effect on the chosen target may say: a permanent (damage: also a player or any target), +1/+1 counters only, no
    /// damage `source` or event amount, until end of turn.</summary>
    public static bool ListTargetEffectOk(System.Text.Json.JsonElement e)
    {
        static string? S(System.Text.Json.JsonElement o, string k) => o.ValueKind == System.Text.Json.JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
        string? node = S(e, "node");
        if (node == null || !e.TryGetProperty("target", out var t) || TriggerTargetSpecOf(t) is not string spec) return false;
        using var d = System.Text.Json.JsonDocument.Parse(spec);
        if (node != "damage" && S(d.RootElement, "of") != "permanent") return false;
        if (node == "damage" && (e.TryGetProperty("source", out _) || (e.TryGetProperty("amount", out var am) && S(am, "kind") == "eventAmount")
            || (e.TryGetProperty("computedAmounts", out var cm) && cm.TryGetProperty("amount", out var ca) && S(ca, "kind") == "eventAmount"))) return false;
        if (node == "addCounters" && S(e, "kind") != "p1p1") return false;
        return !(node is "pump" or "grantKeyword") || !e.TryGetProperty("duration", out _) || S(e, "duration") == "untilEndOfTurn";
    }
    internal static bool IsTriggerObjectRef(System.Text.Json.JsonElement s)
        => s.ValueKind == System.Text.Json.JsonValueKind.String ? s.GetString() == "triggerObject"
            : s.ValueKind == System.Text.Json.JsonValueKind.Object && s.EnumerateObject().Count() == 2 && s.TryGetProperty("of", out var o) && o.ValueKind == System.Text.Json.JsonValueKind.String && o.GetString() == "permanent"
              && s.TryGetProperty("ref", out var r) && r.ValueKind == System.Text.Json.JsonValueKind.String && r.GetString() == "triggerObject";
    /// <summary>A triggered attach that names the trigger object (raw or reduced; manifest `attachTriggerObject`): "to" = attach this to it
    /// (Hero's Blade); "attachment" = attach it to a chosen target permanent (Hammer of Nazahn); null = neither.</summary>
    public static string? AttachTriggerObjectShape(System.Text.Json.JsonElement e)
    {
        if (!e.TryGetProperty("attachment", out var a) || !e.TryGetProperty("to", out var to)) return null;
        bool self = IsSelfSelector(a) || (a.ValueKind == System.Text.Json.JsonValueKind.String && a.GetString() == "self");
        if (self && IsTriggerObjectRef(to)) return "to";
        if (!IsTriggerObjectRef(a) || TriggerTargetSpecOf(to) is not string spec) return null;
        using var d = System.Text.Json.JsonDocument.Parse(spec);
        return d.RootElement.GetProperty("of").GetString() == "permanent" ? "attachment" : null;
    }
    /// <summary>0.3.53 (115.1c): an activated effect's "target creature" with more said about it ("another target creature you control"): these
    /// nodes, `of` permanent, `mode` target, `types` exactly Creature and at least one of the other fields (manifest `qualifiedTarget`).</summary>
    public static readonly string[] QualifiedTargetNodes = { "addCounters", "damage", "destroy", "grantKeyword", "pump", "tap" };
    public static readonly string[] QualifiedTargetFields = { "anySubtypes", "controller", "mode", "notSubtypes", "notTypes", "of", "other", "stats", "subtypes", "supertypes", "types" };
    public static bool IsQualifiedCreatureTarget(System.Text.Json.JsonElement s)
        => IsModeShape(s, "target") && s.EnumerateObject().All(p => QualifiedTargetFields.Contains(p.Name, StringComparer.Ordinal)) && s.EnumerateObject().Count() > 3
           && s.TryGetProperty("types", out var ty) && ty.ValueKind == System.Text.Json.JsonValueKind.Array && ty.GetArrayLength() == 1 && ty[0].ValueKind == System.Text.Json.JsonValueKind.String && ty[0].GetString() == "Creature";
    public static string TargetQualityOf(System.Text.Json.Nodes.JsonObject s)
    {
        var q = s.DeepClone().AsObject();
        foreach (var k in new[] { "of", "mode", "types" }) q.Remove(k);
        return q.ToJsonString();
    }
    /// <summary>0.3.53 (608.2f): the activated nodes that apply to a group of permanents (TriggerGroupFields; manifest `activatedGroups`).</summary>
    public static readonly string[] ActivatedGroupNodes = { "addCounters" };
    public static readonly string[] WatcherSourceFields =
        { "controller", "notSubtypes", "notTypes", "of", "other", "relation", "subtypes", "supertypes", "token", "types" };
    /// <summary>0.3.28: the fields a triggered ability's chosen target may use (manifest `triggerTarget.fields`); the engine builds the
    /// view they read (types, subtypes, controller, mana value, power, toughness, token).</summary>
    /// <summary>0.3.29 (v0.22): the ability kinds whose effect runner implements each flag (manifest `optionalEffects.kinds`). A
    /// triggered ability runs one effect, so "if you do" is implemented only in activated abilities' effect lists. Each `ifYouDid`
    /// effect needs an earlier `optional` effect in the same ability (constraint `ifYouDidNeedsEarlierOptional`, ruling 55a36c4 A2).</summary>
    public static readonly Dictionary<string, string[]> OptionalKinds = new(StringComparer.Ordinal)
    { ["ifYouDid"] = new[] { "activated" }, ["optional"] = new[] { "activated", "triggered" } };
    /// <summary>0.3.46 (v0.30, INT-49, D81): the kinds implementing each flag from v0.30 (a spell's flags only inside an effect list).</summary>
    public static readonly Dictionary<string, string[]> OptionalKindsBatch5b = new(StringComparer.Ordinal)
    { ["ifYouDid"] = new[] { "activated", "spell", "triggered" }, ["ifYouDidNot"] = new[] { "activated", "spell", "triggered" }, ["optional"] = new[] { "activated", "spell", "triggered" } };
    public const string IfYouDidConstraint = "ifYouDidNeedsEarlierOptional";
    public static readonly string[] TriggerTargetFields = { "anyTypes", "controller", "mode", "notSubtypes", "notTypes", "of", "stats", "subtypes", "supertypes", "token", "types" }; // 0.3.35: + supertypes ("target legendary creature you control")
    /// <summary>0.3.28: node -> the slot that must hold a chosen target for the node to be implemented in a triggered ability
    /// (manifest `triggerTarget.implements`): "attach target Equipment ... to it" is; living weapon's "attach this to it" is not yet.</summary>
    public static readonly Dictionary<string, string> TriggerTargetImplements = new(StringComparer.Ordinal) { ["attach"] = "attachment" };
    /// <summary>0.3.35 (ruling deb93ed-card-pool): node -> (the slot holding the chosen target, the slot that must be {self: true})
    /// for the other direction (manifest `triggerTarget.implementsAlso`): "attach this Equipment to target creature you control".</summary>
    public static readonly Dictionary<string, (string Slot, string WithSlot)> TriggerTargetImplementsAlso = new(StringComparer.Ordinal) { ["attach"] = ("to", "attachment") };
    /// <summary>0.3.35: whether effect <paramref name="e"/> (node <paramref name="node"/>, a triggered ability) holds its chosen target in a
    /// slot the manifest names (`implements`, or `implementsAlso` with the other slot {self: true}). Null: the node needs none.</summary>
    public static bool? TriggerTargetSlotOk(string node, System.Text.Json.JsonElement e, bool v36 = false)
    {
        bool any = false;
        if (TriggerTargetImplements.TryGetValue(node, out var slot))
        {
            any = true;
            if (v36 && node == "attach" && AttachTriggerObjectShape(e) != null) return true; // 0.3.53
            if (e.TryGetProperty(slot, out var v) && IsTriggerTargetShape(v)) return true;
        }
        if (TriggerTargetImplementsAlso.TryGetValue(node, out var also))
        {
            any = true;
            if (e.TryGetProperty(also.Slot, out var v) && IsTriggerTargetShape(v) && e.TryGetProperty(also.WithSlot, out var w) && IsSelfSelector(w)) return true;
        }
        return any ? false : null;
    }
    /// <summary>0.3.35: slot <paramref name="name"/> of effect <paramref name="e"/> is `implementsAlso`'s chosen-target slot, with the other
    /// slot {self: true}: the selector there is a chosen target (no word, ridden whole), whatever word it might reduce to.</summary>
    public static bool IsAlsoTargetSlot(System.Text.Json.JsonElement e, string name)
        => e.ValueKind == System.Text.Json.JsonValueKind.Object && e.TryGetProperty("node", out var n) && n.ValueKind == System.Text.Json.JsonValueKind.String
           && TriggerTargetImplementsAlso.TryGetValue(n.GetString()!, out var also) && also.Slot == name
           && e.TryGetProperty(also.WithSlot, out var w) && IsSelfSelector(w);
    public static bool IsSelfSelector(System.Text.Json.JsonElement s)
        => s.ValueKind == System.Text.Json.JsonValueKind.Object && s.TryGetProperty("self", out var b) && b.ValueKind == System.Text.Json.JsonValueKind.True
           && s.EnumerateObject().Count() == 1;
    /// <summary>0.3.36 (v0.25, §8.4): a triggered pump's group ("Samurai creatures you control get +1/+1 until end of turn"): each
    /// permanent of the listed types/subtypes, optionally under a controller; the set is locked at resolution (611.2c).</summary>
    /// <summary>0.3.38 (v0.27, walkthrough 2026-12-12-batch3 §5, rule 10): "damage to each [selector]" in any ability: the permanents
    /// matching as it resolves (608.2h; not targeting), read through the full characteristics view (I21). The fields it may use.</summary>
    public static readonly string[] DamageEachFields =
        { "anyKeywords", "anyTypes", "attackedThisTurn", "controller", "mode", "notKeywords", "notSubtypes", "notTypes", "of", "other", "stats", "subtypes", "supertypes", "types" };
    /// <summary>0.3.38: the effect nodes and ability kinds that take a `mode: each` permanent set or a `mode: random` pick at `target`
    /// (manifest `eachTarget` / `randomTarget`).</summary>
    public static readonly Dictionary<string, string[]> DamageEachNodes = new(StringComparer.Ordinal) { ["damage"] = new[] { "activated", "spell", "triggered" } };
    public static readonly Dictionary<string, string[]> RandomTargetNodes = new(StringComparer.Ordinal) { ["destroy"] = new[] { "activated" } };
    public static bool IsDamageEachShape(System.Text.Json.JsonElement s) => IsModeShape(s, "each");
    /// <summary>0.3.48 (v0.32, D83; 608.2c): "a [selector]" the controller chooses as the effect resolves (not targeting): `mode: chosen`
    /// over permanents (manifest `chosenObjects`).</summary>
    public static bool IsChosenShape(System.Text.Json.JsonElement s) => IsModeShape(s, "chosen");
    public static readonly Dictionary<string, string[]> ChosenObjectNodes = new(StringComparer.Ordinal) { ["moveZone"] = new[] { "triggered" } };
    /// <summary>0.3.38 (§5): "a [selector] chosen at random": one of the permanents matching as it resolves, drawn from the seeded stream
    /// (RandomChosenEvent, I8); not targeting (hexproof does not stop it).</summary>
    public static bool IsRandomShape(System.Text.Json.JsonElement s) => IsModeShape(s, "random");
    private static bool IsModeShape(System.Text.Json.JsonElement s, string mode)
        => s.ValueKind == System.Text.Json.JsonValueKind.Object
           && s.TryGetProperty("of", out var of) && of.ValueKind == System.Text.Json.JsonValueKind.String && of.GetString() == "permanent"
           && s.TryGetProperty("mode", out var md) && md.ValueKind == System.Text.Json.JsonValueKind.String && md.GetString() == mode
           && s.EnumerateObject().All(p => DamageEachFields.Contains(p.Name, StringComparer.Ordinal));

    public static bool IsGroupPumpShape(System.Text.Json.JsonElement s)
        => s.ValueKind == System.Text.Json.JsonValueKind.Object
           && s.TryGetProperty("of", out var of) && of.ValueKind == System.Text.Json.JsonValueKind.String && of.GetString() == "permanent"
           && s.TryGetProperty("mode", out var md) && md.ValueKind == System.Text.Json.JsonValueKind.String && md.GetString() == "each"
           && s.EnumerateObject().All(p => TriggerGroupFields.Contains(p.Name, StringComparer.Ordinal));

    /// <summary>0.3.51 (v0.35, E6b; 611.2c; manifest spellGroups): a spell's group: {of: permanent, mode: each} with SpellGroupFields only.</summary>
    public static bool IsDestroyGroupShape(System.Text.Json.JsonElement s) // E9b (manifest destroyGroup)
        => s.ValueKind == System.Text.Json.JsonValueKind.Object
           && s.TryGetProperty("of", out var of) && of.ValueKind == System.Text.Json.JsonValueKind.String && of.GetString() == "permanent"
           && s.TryGetProperty("mode", out var md) && md.ValueKind == System.Text.Json.JsonValueKind.String && md.GetString() == "each"
           && s.EnumerateObject().All(p => DslVocabulary.DestroyGroupFields.Contains(p.Name, StringComparer.Ordinal));
    /// <summary>E9b (603.3d, 115.1d; manifest perOpponentTarget): exactly "up to one target creature that player controls", for each opponent.</summary>
    private static readonly System.Text.Json.JsonElement PerOpponentTarget = J("{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"eachOpponent\",\"quantity\":{\"kind\":\"upTo\",\"n\":1}}");
    public static bool IsPerOpponentTargetShape(System.Text.Json.JsonElement s) => System.Text.Json.JsonElement.DeepEquals(s, PerOpponentTarget);
    /// <summary>E9b (603.12, 508.5, 610.3; manifest counterThenExile): exactly "put a +1/+1 counter on it. When you do, exile target creature defending
    /// player controls with power less than this creature's power until this creature leaves the battlefield", of "whenever this attacks".</summary>
    internal const string PowerBelowSource = "\"op\":\"<\",\"value\":{\"kind\":\"statOf\",\"stat\":\"power\",\"of\":\"source\"}";
    internal const string PowerBelowSourceSpec = "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"opponent\",\"stats\":[{\"stat\":\"power\"," + PowerBelowSource + "}]}";
    private static readonly System.Text.Json.JsonElement CounterThenExile = J("[{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":1,\"target\":{\"self\":true}},{\"node\":\"reflexive\",\"when\":{\"countersPut\":true},\"ability\":{\"effects\":[{\"node\":\"moveZone\",\"destination\":\"exile\",\"until\":\"sourceLeaves\",\"target\":"
        + PowerBelowSourceSpec.Replace("\"opponent\"", "\"defendingPlayer\"") + "}]}}]");
    private static readonly System.Text.Json.JsonElement CounterThenExileTrigger = J("{\"on\":\"attacks\",\"source\":{\"self\":true}}");
    public static bool IsCounterThenExileShape(System.Text.Json.JsonElement effects) => System.Text.Json.JsonElement.DeepEquals(effects, CounterThenExile);
    public static bool IsCounterThenExileTrigger(System.Text.Json.JsonElement ability) => ability.TryGetProperty("trigger", out var t) && System.Text.Json.JsonElement.DeepEquals(t, CounterThenExileTrigger);
    /// <summary>E9b (701.21a; manifest playerSacrifice): exactly {of: permanent, mode: chosen, controller: triggerPlayer}.</summary>
    public static bool IsPlayerSacrificeShape(System.Text.Json.JsonElement s)
        => s.ValueKind == System.Text.Json.JsonValueKind.Object && s.EnumerateObject().Count() == PlayerSacrificeTarget.Count
           && PlayerSacrificeTarget.All(f => s.TryGetProperty(f.Key, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String && v.GetString() == f.Value);
    private static readonly Dictionary<string, string> PlayerSacrificeTarget = new() { ["of"] = "permanent", ["mode"] = "chosen", ["controller"] = "triggerPlayer" };
    public static bool IsSpellGroupShape(System.Text.Json.JsonElement s)
        => s.ValueKind == System.Text.Json.JsonValueKind.Object
           && s.TryGetProperty("of", out var of) && of.ValueKind == System.Text.Json.JsonValueKind.String && of.GetString() == "permanent"
           && s.TryGetProperty("mode", out var md) && md.ValueKind == System.Text.Json.JsonValueKind.String && md.GetString() == "each"
           && s.EnumerateObject().All(p => DslVocabulary.SpellGroupFields.Contains(p.Name, StringComparer.Ordinal));

    /// <summary>0.3.36 (v0.25, §8.3): Celestial Armor's two effects: attach this to the chosen target, then that creature gains keywords.</summary>
    public static bool IsAttachThenGrantShape(System.Text.Json.JsonElement effects)
    {
        if (effects.ValueKind != System.Text.Json.JsonValueKind.Array || effects.GetArrayLength() != 2) return false;
        var a = effects[0]; var g = effects[1];
        static string? Node(System.Text.Json.JsonElement e) => e.TryGetProperty("node", out var n) && n.ValueKind == System.Text.Json.JsonValueKind.String ? n.GetString() : null;
        return Node(a) == "attach" && a.TryGetProperty("attachment", out var at) && at.ValueKind == System.Text.Json.JsonValueKind.Object
               && at.TryGetProperty("self", out var sf) && sf.ValueKind == System.Text.Json.JsonValueKind.True
               && a.TryGetProperty("to", out var to) && IsTriggerTargetShape(to)
               && Node(g) == "grantKeyword" && g.TryGetProperty("target", out var gt) && gt.ValueKind == System.Text.Json.JsonValueKind.Object
               && gt.TryGetProperty("ref", out var rf) && rf.ValueKind == System.Text.Json.JsonValueKind.String && rf.GetString() == "chosenTarget";
    }

    /// <summary>0.3.42 (v0.28, §10; 603.12, 115.1d): Thorin, Mountain-king's two effects (manifest `attachThenReflexive`): attach any
    /// number of target Equipment you control (`attachment` a chosen-target selector with `quantity` upTo) to target creature you
    /// control (`to`, a triggerTarget shape), then a reflexive trigger "when one or more Equipment become attached to that creature this
    /// way" whose one effect is "that creature deals damage equal to its power to up to one target creature". The whole pair is this
    /// one shape; neither part is implemented alone.</summary>
    public static readonly string[] ReflexiveAttachmentFields = { "controller", "mode", "of", "quantity", "subtypes", "types" };
    public static readonly string[] ReflexiveDamageTargetFields = { "mode", "of", "quantity", "subtypes", "types" };
    public static readonly string[] ReflexiveWhen = { "attachedThisWay" };
    public static bool IsAttachThenReflexiveShape(System.Text.Json.JsonElement effects)
    {
        const System.Text.Json.JsonValueKind O = System.Text.Json.JsonValueKind.Object, A = System.Text.Json.JsonValueKind.Array, S = System.Text.Json.JsonValueKind.String;
        static string? Str(System.Text.Json.JsonElement o, string k) => o.ValueKind == O && o.TryGetProperty(k, out var v) && v.ValueKind == S ? v.GetString() : null;
        static bool Keys(System.Text.Json.JsonElement o, params string[] ks) => o.ValueKind == O && o.EnumerateObject().All(p => ks.Contains(p.Name, StringComparer.Ordinal))
            && ks.All(k => o.TryGetProperty(k, out _));
        static bool Strings(System.Text.Json.JsonElement o, string k, string[]? only)
            => !o.TryGetProperty(k, out var v) || (v.ValueKind == A && v.GetArrayLength() > 0 && v.EnumerateArray().All(x => x.ValueKind == S && (only == null || only.Contains(x.GetString()!, StringComparer.Ordinal))));
        static bool UpTo(System.Text.Json.JsonElement o, int? exactN)
        {
            if (!o.TryGetProperty("quantity", out var q) || q.ValueKind != O || Str(q, "kind") != "upTo" || q.EnumerateObject().Any(p => p.Name is not ("kind" or "n"))) return false;
            bool hasN = q.TryGetProperty("n", out var n);
            if (exactN is int en) return hasN && n.TryGetInt32(out int nv) && nv == en;
            return !hasN || (n.TryGetInt32(out int m) && m >= 1);
        }
        if (effects.ValueKind != A || effects.GetArrayLength() != 2) return false;
        var at = effects[0]; var rf = effects[1];
        if (!Keys(at, "node", "attachment", "to") || Str(at, "node") != "attach") return false;
        var am = at.GetProperty("attachment");
        if (am.ValueKind != O || Str(am, "of") != "permanent" || Str(am, "mode") != "target" || Str(am, "controller") != "you"
            || !am.EnumerateObject().All(p => ReflexiveAttachmentFields.Contains(p.Name, StringComparer.Ordinal))
            || !Strings(am, "subtypes", null) || !Strings(am, "types", DslVocabulary.CardTypeNames.ToArray()) || !UpTo(am, null)) return false;
        if (!IsTriggerTargetShape(at.GetProperty("to"))) return false;
        if (!Keys(rf, "node", "when", "ability") || Str(rf, "node") != "reflexive") return false;
        var wh = rf.GetProperty("when");
        if (!Keys(wh, "attachedThisWay") || !Keys(wh.GetProperty("attachedThisWay"), "atLeast")
            || !wh.GetProperty("attachedThisWay").GetProperty("atLeast").TryGetInt32(out int al) || al != 1) return false;
        var ab = rf.GetProperty("ability");
        if (!Keys(ab, "effects") || ab.GetProperty("effects").ValueKind != A || ab.GetProperty("effects").GetArrayLength() != 1) return false;
        var d = ab.GetProperty("effects")[0];
        if (!Keys(d, "node", "source", "amount", "target") || Str(d, "node") != "damage") return false;
        var src = d.GetProperty("source");
        if (!Keys(src, "of", "ref") || Str(src, "of") != "permanent" || Str(src, "ref") != "triggerObject") return false;
        var amt = d.GetProperty("amount");
        if (!Keys(amt, "kind", "stat", "of") || Str(amt, "kind") != "statOf" || Str(amt, "stat") != "power" || Str(amt, "of") != "triggerObject") return false;
        var t = d.GetProperty("target");
        return t.ValueKind == O && Str(t, "of") == "permanent" && Str(t, "mode") == "target"
               && t.EnumerateObject().All(p => ReflexiveDamageTargetFields.Contains(p.Name, StringComparer.Ordinal))
               && Strings(t, "subtypes", null) && Strings(t, "types", DslVocabulary.CardTypeNames.ToArray()) && UpTo(t, 1);
    }

    /// <summary>0.3.42 (v0.28, §9): the keyword abilities a grantAbility may give (its expansion is the granted ability).</summary>
    public static readonly string[] GrantedKeywordAbilities = { "equip", "myriad" };
    /// <summary>E9b: the granted ones that are also the same engine ability when printed (myriad). Printed equip keeps its expansion (702.6a).</summary>
    public static readonly Dictionary<string, string> PrintedKeywordAbilitiesSince = new() { ["myriad"] = DslVocabulary.Batch9bSince };
    public static readonly Dictionary<string, string> GrantedKeywordAbilitiesSince = new() { ["equip"] = DslVocabulary.Batch9aSince }; // E9a row 3 (Puresteel Paladin)

    /// <summary>0.3.42 (v0.28, §5): Genji Glove's two effects: untap the trigger object, then an additional combat phase.</summary>
    public static bool IsUntapThenExtraCombatShape(System.Text.Json.JsonElement effects)
    {
        if (effects.ValueKind != System.Text.Json.JsonValueKind.Array || effects.GetArrayLength() != 2) return false;
        var u = effects[0]; var x = effects[1];
        static string? Node(System.Text.Json.JsonElement e) => e.ValueKind == System.Text.Json.JsonValueKind.Object && e.TryGetProperty("node", out var n) && n.ValueKind == System.Text.Json.JsonValueKind.String ? n.GetString() : null;
        return Node(u) == "untap" && u.TryGetProperty("target", out var t) && t.ValueKind == System.Text.Json.JsonValueKind.Object
               && t.TryGetProperty("ref", out var rf) && rf.ValueKind == System.Text.Json.JsonValueKind.String && rf.GetString() == "triggerObject"
               && Node(x) == "additionalCombatPhase";
    }

    /// <summary>0.3.42 (v0.28, §7): an activated damage's "target attacking or blocking creature" (manifest `combatTarget`): of permanent,
    /// mode target, types [Creature], and either `state` (attacking/blocking, all must hold) or `anyOf` whose members are each one
    /// one-value `state`. <see cref="CombatQuality"/> is the part the target word doesn't say.</summary>
    public static readonly string[] CombatStates = { "attacking", "blocking" };
    public static readonly Dictionary<string, string[]> CombatTargetNodes = new(StringComparer.Ordinal) { ["damage"] = new[] { "activated" } };
    public static bool IsCombatTargetShape(System.Text.Json.JsonElement s)
    {
        static string? S(System.Text.Json.JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
        static bool States(System.Text.Json.JsonElement o, bool one) => o.TryGetProperty("state", out var st) && st.ValueKind == System.Text.Json.JsonValueKind.Array
            && st.GetArrayLength() >= 1 && (!one || st.GetArrayLength() == 1)
            && st.EnumerateArray().All(x => x.ValueKind == System.Text.Json.JsonValueKind.String && CombatStates.Contains(x.GetString()!, StringComparer.Ordinal));
        if (s.ValueKind != System.Text.Json.JsonValueKind.Object || S(s, "of") != "permanent" || S(s, "mode") != "target") return false;
        if (!(s.TryGetProperty("types", out var ty) && ty.ValueKind == System.Text.Json.JsonValueKind.Array && ty.GetArrayLength() == 1 && ty[0].GetString() == "Creature")) return false;
        var names = s.EnumerateObject().Select(p => p.Name).Where(n => n is not ("of" or "mode" or "types")).ToList();
        if (names.Count != 1) return false;
        if (names[0] == "state") return States(s, false);
        return names[0] == "anyOf" && s.GetProperty("anyOf") is var ao && ao.ValueKind == System.Text.Json.JsonValueKind.Array && ao.GetArrayLength() >= 2
               && ao.EnumerateArray().All(m => m.ValueKind == System.Text.Json.JsonValueKind.Object && m.EnumerateObject().Count() == 1 && States(m, true));
    }
    /// <summary>The selector JSON of a combat target's state part (`state` or `anyOf`), ANDed with targetCreature by the engine.</summary>
    public static string CombatQuality(System.Text.Json.Nodes.JsonObject s)
    {
        var q = new System.Text.Json.Nodes.JsonObject();
        foreach (var k in new[] { "anyOf", "state" }) if (s[k] is { } v) q[k] = v.DeepClone();
        return q.ToJsonString();
    }

    /// <summary>0.3.42 (v0.28, §8, Goldspan): a grantAbility static's "[subtype]s you control" (manifest `grantAffected`): of permanent,
    /// mode each, controller you, a non-empty `subtypes`, nothing else. It rides whole as the static's target (TeamMatches parses it).</summary>
    public static readonly string[] GrantAffectedFields = { "controller", "mode", "of", "subtypes" };
    public static readonly string[] GrantAffectedNodes = { "grantAbility" };
    public static bool IsGrantAffectedShape(System.Text.Json.JsonElement s)
    {
        static string? S(System.Text.Json.JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
        return s.ValueKind == System.Text.Json.JsonValueKind.Object && S(s, "of") == "permanent" && S(s, "mode") == "each" && S(s, "controller") == "you"
               && s.TryGetProperty("subtypes", out var st) && st.ValueKind == System.Text.Json.JsonValueKind.Array && st.GetArrayLength() >= 1
               && s.EnumerateObject().All(p => GrantAffectedFields.Contains(p.Name, StringComparer.Ordinal));
    }

    /// <summary>0.3.45 (v0.29, §3): the filtered static `affected` (manifest `filteredAffected`): of permanent, mode each, at least one of
    /// types/subtypes, the other fields from FilteredAffectedFields. It rides whole as the static's target (TeamMatches parses it).</summary>
    public static readonly string[] FilteredAffectedFields = { "controller", "mode", "notTypes", "of", "other", "subtypes", "types" };
    /// <summary>E8a: "artifacts and creatures you control" (Thorin), "creature token that's enchanted or equipped" (Koll).</summary>
    public static readonly Dictionary<string, string> FilteredAffectedFieldsSince = new() { ["anyTypes"] = DslVocabulary.Batch8aSince, ["attachedBy"] = DslVocabulary.Batch8aSince, ["token"] = DslVocabulary.Batch8aSince, ["state"] = RiderEffects.Since, ["sharesWithHost"] = EquipmentRules.Since };
    /// <summary>D97 (110.5): the statuses a filtered affected may ask for, one of them, and the static nodes that read them.</summary>
    public static readonly string[] FilteredAffectedStates = { "tapped", "untapped" }, FilteredAffectedStateNodes = { "grantAbility", "grantKeyword", "modifyPT" };
    /// <summary>E8a row 2: the conditions a rule static's `while` may be (manifest `ruleStaticWhile`), and only alone.</summary>
    public static readonly string[] RuleStaticConditions = { "enduringStory" };
    public static readonly Dictionary<string, string[]> RuleStaticPlayers = new() { ["cantCast"] = new[] { "eachPlayer" }, ["castAsThoughFlash"] = new[] { "you" }, [DslVocabulary.CastForManaValue] = new[] { "you" }, [CantBeCountered.Node] = new[] { "you" }, [LibraryTop.Cast] = new[] { "you" }, [GraveyardStatic.Node] = new[] { "you" } };
    public static readonly string[] RuleStaticWhileNodes = { "attackCost", "extraTrigger" };
    /// <summary>E8a rows 7, 10: the common static fields a rule static does not take (manifest `ruleStaticPlayers.without`).</summary>
    public static readonly Dictionary<string, string[]> RuleStaticWithout = new() { ["castAsThoughFlash"] = new[] { "affected", "while", "zone" }, [DslVocabulary.CastForManaValue] = new[] { "affected", "while", "zone" }, ["extraTrigger"] = new[] { "zone" }, [LegendRule.Node] = new[] { "while", "zone" }, [CantBeCountered.Node] = CantBeCountered.Without, [LibraryTop.Cast] = LibraryTop.Without, [GraveyardStatic.Node] = GraveyardStatic.Without };
    public static bool IsRuleStaticWhile(string json)
    {
        using var d = System.Text.Json.JsonDocument.Parse(json);
        return d.RootElement.TryGetProperty("condition", out var c) && c.ValueKind == System.Text.Json.JsonValueKind.String && RuleStaticConditions.Contains(c.GetString()!, StringComparer.Ordinal);
    }
    public static readonly string[] FilteredAffectedNodes = { "extraTrigger", "grantAbility", "grantKeyword", "modifyPT" };
    /// <summary>0.3.45 (v0.29): static nodes taking an amount object in power/toughness (manifest `staticAmountNodes`).</summary>
    public static readonly string[] StaticAmountNodes = { "modifyPT" };
    public static bool IsFilteredAffectedShape(System.Text.Json.JsonElement s, bool e8a = true, bool state = true, bool host = true)
    {
        static string? S(System.Text.Json.JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
        static bool L(System.Text.Json.JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.Array && v.GetArrayLength() >= 1;
        return s.ValueKind == System.Text.Json.JsonValueKind.Object && S(s, "of") == "permanent" && S(s, "mode") == "each" && (L(s, "subtypes") || L(s, "types") || e8a && L(s, "anyTypes"))
               && s.EnumerateObject().All(p => FilteredAffectedFields.Contains(p.Name, StringComparer.Ordinal) || (p.Name == "state" ? state && p.Value.ValueKind == System.Text.Json.JsonValueKind.Array && p.Value.GetArrayLength() == 1 && p.Value[0].ValueKind == System.Text.Json.JsonValueKind.String && FilteredAffectedStates.Contains(p.Value[0].GetString()!, StringComparer.Ordinal)
                   : p.Name == "sharesWithHost" ? host : e8a && FilteredAffectedFieldsSince.ContainsKey(p.Name)));
    }

    /// <summary>0.3.42 (v0.28, §8, Reliquary Tower): a rule static's affected player "you" (manifest `playerAffected`): exactly
    /// {of: player, controller: you}; it reduces to the target word "you", read only by these rule statics.</summary>
    public static readonly string[] PlayerAffectedFields = { "controller", "of" };
    public static readonly string[] PlayerAffectedNodes = { "noMaximumHandSize" };
    public static bool IsPlayerAffectedShape(System.Text.Json.JsonElement s)
    {
        static string? S(System.Text.Json.JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
        return s.ValueKind == System.Text.Json.JsonValueKind.Object && S(s, "of") == "player" && S(s, "controller") == "you"
               && s.EnumerateObject().All(p => PlayerAffectedFields.Contains(p.Name, StringComparer.Ordinal));
    }

    /// <summary>0.3.42 (v0.28, §6): a chosen card in your graveyard (manifest `triggerTarget.graveyardCard`).</summary>
    public static readonly string[] GraveyardCardTargetFields = { "anyTypes", "controller", "mode", "notTypes", "of", "subtypes", "supertypes", "types", "zone" };

    // ---------------------------------------------------------------- 0.3.49 (v0.33, D84): zone returns (E6a part 3)
    public static string[] ZoneReturnUnder => new[] { "owner", "you" };
    public static string[] ZoneReturnUntil => new[] { "sourceLeaves" };
    public static string[] ZoneReturnDelay => new[] { "endStep" };
    /// <summary>The nodes and ability kinds taking a chosen card in your graveyard as `target` (with the destinations), from v0.33. Its
    /// selector may also hold `anyOf` (members over printed types and subtypes: "Dragon creature card or Ugin planeswalker card").</summary>
    public static Dictionary<string, Dictionary<string, string[]>> GraveyardCardMoveNodes => new(StringComparer.Ordinal)
    { ["moveZone"] = new(StringComparer.Ordinal) { ["activated"] = new[] { "battlefield", "hand" }, ["triggered"] = new[] { "battlefield", "hand" } } };
    public static string[] GraveyardCardAnyOfMemberFields => new[] { "subtypes", "types" };
    /// <summary>"Sacrifice a land" as an activation cost: a permanent you control, chosen as the ability is activated (602.2b via 601.2h).</summary>
    public static string[] SacrificeChosenFields => new[] { "controller", "of", "subtypes", "types" };
    /// <summary>The triggered moveZone to exile "until ~ leaves the battlefield" (610.3): a chosen target of any controller.</summary>
    public static string[] ExileUntilTargetFields => new[] { "anyTypes", "controller", "mode", "notTypes", "of", "subtypes", "types" };
    /// <summary>Effect nodes that make an activated ability a mana ability (605.1a): a sacrifice-a-[selector] cost is not implemented there.</summary>
    public static string[] SacrificeChosenNotWithEffects => new[] { "addMana", "addManaIdentity" };
    /// <summary>An ability that works from the graveyard ("return this card to your hand"): its one effect, and the costs it can't have
    /// (by kind, and those whose selector is {self: true}).</summary>
    public static string[] SelfFromGraveyardCostsNot => new[] { "exert", "removeCounters", "tap", "untap" };
    public static string[] SelfFromGraveyardSelfCostsNot => new[] { "discard", "sacrifice" };

    /// <summary>E8a row 4 (manifest zoneReturns.diedCard): "whenever another [creature] dies, return it to its owner's hand": the one effect
    /// of a trigger that sees another permanent die ("one or more" and a second event have no single card), without flags or later slots.</summary>
    internal static bool DiedCardReturnOk(System.Text.Json.JsonElement trigger, System.Text.Json.JsonElement e)
    {
        static string? S(System.Text.Json.JsonElement x, string f) => x.TryGetProperty(f, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
        bool toBattlefield = e.TryGetProperty("target", out var tgt) && IsDiedCardOfSubtype(tgt); // E9b
        return S(trigger, "on") == "dies" && !trigger.TryGetProperty("orOn", out _) && !trigger.TryGetProperty("oneOrMore", out _)
            && (trigger.TryGetProperty("watcherSource", out var src) || trigger.TryGetProperty("source", out src)) && src.ValueKind == System.Text.Json.JsonValueKind.Object && S(src, "of") == "permanent"
            && S(e, "destination") == (toBattlefield ? "battlefield" : "hand") && (!toBattlefield || S(e, "under") == "you")
            && e.EnumerateObject().All(p => p.Name is "node" or "destination" or "target" || (toBattlefield && p.Name == "under"));
    }
    /// <summary>E9b (603.10a, 400.7e; manifest zoneReturns.diedCardToBattlefield): "return that card to the battlefield under your control if it's a
    /// [subtype] card": the card's subtypes, judged as it resolves. Same triggers as diedCard.</summary>
    internal static bool IsDiedCardOfSubtype(System.Text.Json.JsonElement t)
        => t.ValueKind == System.Text.Json.JsonValueKind.Object && t.EnumerateObject().Count() == 3
           && t.TryGetProperty("of", out var o) && o.ValueKind == System.Text.Json.JsonValueKind.String && o.GetString() == "card"
           && t.TryGetProperty("ref", out var r) && r.ValueKind == System.Text.Json.JsonValueKind.String && r.GetString() == "triggerObject"
           && t.TryGetProperty("subtypes", out var s) && s.ValueKind == System.Text.Json.JsonValueKind.Array && s.GetArrayLength() > 0
           && s.EnumerateArray().All(x => x.ValueKind == System.Text.Json.JsonValueKind.String && x.GetString()!.Length > 0);
    /// <summary>E9b (603.10a; manifest zoneReturns.exileHost): "when this is put into a graveyard from the battlefield, exile equipped creature".</summary>
    private static readonly System.Text.Json.JsonElement ExileHostTrigger = J("{\"on\":\"dies\",\"source\":{\"self\":true}}");
    private static readonly System.Text.Json.JsonElement ExileHost = J("{\"node\":\"moveZone\",\"destination\":\"exile\",\"target\":{\"of\":\"permanent\",\"relation\":\"host\"}}");
    internal static bool IsExileHostTarget(System.Text.Json.JsonElement t) => System.Text.Json.JsonElement.DeepEquals(t, ExileHost.GetProperty("target"));
    internal static bool IsExileHostShape(System.Text.Json.JsonElement e) => System.Text.Json.JsonElement.DeepEquals(e, ExileHost);
    internal static bool ExileHostOk(System.Text.Json.JsonElement trigger, System.Text.Json.JsonElement e) => System.Text.Json.JsonElement.DeepEquals(trigger, ExileHostTrigger) && IsExileHostShape(e);
    private static Dictionary<string, object> ZoneReturnsManifest() => new()
    {
        ["since"] = DslVocabulary.Batch6a3Since,
        ["graveyardCard"] = new Dictionary<string, object>
        {
            ["nodes"] = GraveyardCardMoveNodes.ToDictionary(k => k.Key, k => (object)k.Value.OrderBy(x => x.Key, StringComparer.Ordinal).ToDictionary(x => x.Key, x => (object)x.Value)),
            ["anyOfMemberFields"] = GraveyardCardAnyOfMemberFields, // `anyOf`: at least 2 members, each non-empty, only these fields
            ["shape"] = "triggerTarget.graveyardCard", // of, mode, controller, zone and fields as that entry gives them
            ["notFromZone"] = "graveyard",
        },
        // "Return this card from your graveyard to your hand": an activated ability with zone graveyard, moveZone of {self: true} to hand.
        // An activated ability with `zone: graveyard` is implemented only as this one effect, without the costs listed (by kind, or with
        // selector {self: true}); a graveyard card target is not implemented from such an ability (`graveyardCard.notFromZone`).
        ["selfFromGraveyard"] = new Dictionary<string, object> { ["kind"] = "activated", ["zone"] = "graveyard", ["node"] = "moveZone", ["target"] = new Dictionary<string, object> { ["self"] = true }, ["destinations"] = new[] { "hand" },
            ["effects"] = 1, ["costsNot"] = SelfFromGraveyardCostsNot, ["selfCostsNot"] = SelfFromGraveyardSelfCostsNot },
        // E8a row 5: `countOnlyCost`: a sacrifice cost with `count` has this selector shape, and with a count above 1 is the ability's only cost.
        // "Sacrifice a land": an activated ability's sacrifice cost whose selector is this shape (one such cost; never in a mana ability).
        ["sacrificeChosen"] = new Dictionary<string, object> { ["of"] = "permanent", ["controller"] = "you", ["fields"] = SacrificeChosenFields, ["max"] = 1, ["countOnlyCost"] = true, ["notWithEffects"] = SacrificeChosenNotWithEffects },
        // Banishing Light: a triggered moveZone to exile with `until` sourceLeaves and a chosen target (of permanent, any controller).
        ["exileUntil"] = new Dictionary<string, object> { ["kind"] = "triggered", ["node"] = "moveZone", ["destination"] = "exile", ["until"] = ZoneReturnUntil,
            ["target"] = new Dictionary<string, object> { ["of"] = "permanent", ["mode"] = "target", ["fields"] = ExileUntilTargetFields, ["fieldsSince"] = new Dictionary<string, object> { ["anyTypes"] = AuraRules.Since } } },
        // A spell's list "exile target creature(s) you control, then return that card (those cards) to the battlefield": the second
        // effect's target is `ref` movedByPreviousEffect with `under` (required) and optional `delayUntil` (the next end step).
        ["returnMoved"] = new Dictionary<string, object> { ["shape"] = "moveZone.movedByPreviousEffect", ["destination"] = "battlefield", ["under"] = ZoneReturnUnder,
            ["delayUntil"] = ZoneReturnDelay, ["after"] = "moveZone.targetCreatureYouControl", ["afterDestination"] = "exile" },
        // "Any number of target ...": the spell's targeted list effect's selector may hold quantity {kind: upTo} with no `n` (601.2c, 115.1d).
        ["targetQuantity"] = new Dictionary<string, object> { ["kinds"] = new[] { "upTo" }, ["shapes"] = new[] { "moveZone.targetCreatureYouControl" } },
        // E8a row 4: a triggered ability's only effect, on a trigger of `event` alone (not "one or more") whose source is `sourceOf`: the card
        // the trigger object became returns to its owner's hand. No other slot or flag.
        ["diedCard"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch8aSince, ["kind"] = "triggered", ["event"] = "dies", ["sourceOf"] = "permanent", ["node"] = "moveZone",
            ["target"] = new Dictionary<string, object> { ["of"] = "permanent", ["ref"] = "triggerObject" }, ["destinations"] = new[] { "hand" } },
        // E9b: the same triggers as `diedCard`; `target` plus a non-empty `subtypes` (any of them, the card's own, judged as it resolves).
        ["diedCardToBattlefield"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch9bSince, ["kind"] = "triggered", ["node"] = "moveZone",
            ["target"] = new Dictionary<string, object> { ["of"] = "card", ["ref"] = "triggerObject" }, ["targetAlso"] = "subtypes", ["destination"] = "battlefield", ["under"] = "you" },
        // E9b: exactly this one effect of exactly this trigger (the permanent it was attached to as it left).
        ["exileHost"] = new Dictionary<string, object> { ["since"] = DslVocabulary.Batch9bSince, ["kind"] = "triggered", ["trigger"] = ExileHostTrigger, ["effect"] = ExileHost },
        // A trigger source "this creature or a commander you control": `anyOf` of exactly these two members (either order), any event.
        ["triggerSourceAnyOf"] = new Dictionary<string, object> {
            ["members"] = new object[] { new Dictionary<string, object> { ["self"] = true }, new Dictionary<string, object> { ["of"] = "permanent", ["controller"] = "you", ["commander"] = true } } },
    };

    /// <summary>The fields a replacement ability takes, by level: the ability itself, its `replaces`, its `instead` (manifest `replacementFields`).</summary>
    public static readonly SortedDictionary<string, string[]> ReplacementFields = new(StringComparer.Ordinal)
    {
        ["ability"] = new[] { "duration", "instead", "kind", "optionalCost", "replaces", "unless", "while" },
        ["instead"] = new[] { "amount", "choose", "destination", "kind", "mode", "node", "of", "optional", "options", "target", "token" },
        ["replaces"] = new[] { "affected", "damageScope", "event", "fromZone", "scope", "source", "toZone" },
    };
    public static bool IsGraveyardCardTargetShapeV33(System.Text.Json.JsonElement s)
    {
        if (IsGraveyardCardTargetShape(s)) return true;
        if (s.ValueKind != System.Text.Json.JsonValueKind.Object || !s.TryGetProperty("anyOf", out var ao) || ao.ValueKind != System.Text.Json.JsonValueKind.Array || ao.GetArrayLength() < 2) return false;
        if (!ao.EnumerateArray().All(m => m.ValueKind == System.Text.Json.JsonValueKind.Object && m.EnumerateObject().Any()
            && m.EnumerateObject().All(p => GraveyardCardAnyOfMemberFields.Contains(p.Name, StringComparer.Ordinal)))) return false;
        var rest = new System.Text.Json.Nodes.JsonObject();
        foreach (var p in s.EnumerateObject()) if (p.Name != "anyOf") rest[p.Name] = System.Text.Json.Nodes.JsonNode.Parse(p.Value.GetRawText());
        using var d = System.Text.Json.JsonDocument.Parse(rest.ToJsonString());
        return IsGraveyardCardTargetShape(d.RootElement);
    }
    public static bool IsSacrificeChosenShape(System.Text.Json.JsonElement s)
    {
        static string? S(System.Text.Json.JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
        return s.ValueKind == System.Text.Json.JsonValueKind.Object && S(s, "of") == "permanent" && S(s, "controller") == "you"
               && s.EnumerateObject().All(p => SacrificeChosenFields.Contains(p.Name, StringComparer.Ordinal));
    }
    public static bool IsExileUntilTargetShape(System.Text.Json.JsonElement s)
    {
        static string? S(System.Text.Json.JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
        return s.ValueKind == System.Text.Json.JsonValueKind.Object && S(s, "of") == "permanent" && S(s, "mode") == "target"
               && s.EnumerateObject().All(p => ExileUntilTargetFields.Contains(p.Name, StringComparer.Ordinal));
    }
    /// <summary>E8a row 2 (Fíli, 603.2c): "whenever ~ or another [selector] enters": {"anyOf":[{"self":true}, W]}, W a watcher source with
    /// `other: true` (either order; manifest `selfOrAnother`). One trigger per permanent that enters, the card itself included. Returns W.</summary>
    public static System.Text.Json.JsonElement? SelfOrAnother(System.Text.Json.JsonElement s)
    {
        if (s.ValueKind != System.Text.Json.JsonValueKind.Object || s.EnumerateObject().Count() != 1 || !s.TryGetProperty("anyOf", out var ao)
            || ao.ValueKind != System.Text.Json.JsonValueKind.Array || ao.GetArrayLength() != 2) return null;
        bool Self(System.Text.Json.JsonElement m) => m.ValueKind == System.Text.Json.JsonValueKind.Object && m.EnumerateObject().Count() == 1 && m.TryGetProperty("self", out var v) && v.ValueKind == System.Text.Json.JsonValueKind.True;
        bool Other(System.Text.Json.JsonElement m) => IsWatcherShape(m) && !m.TryGetProperty("relation", out _) && m.TryGetProperty("other", out var v) && v.ValueKind == System.Text.Json.JsonValueKind.True;
        return Self(ao[0]) && Other(ao[1]) ? ao[1] : Self(ao[1]) && Other(ao[0]) ? ao[0] : null;
    }
    /// <summary>The trigger event is entersBattlefield alone (the only one selfOrAnother is implemented for).</summary>
    public static bool IsEntersOnly(System.Text.Json.JsonElement trigger) => trigger.ValueKind == System.Text.Json.JsonValueKind.Object
        && trigger.TryGetProperty("on", out var on) && on.ValueKind == System.Text.Json.JsonValueKind.String && on.GetString() == "entersBattlefield" && !trigger.TryGetProperty("orOn", out _);
    /// <summary>{"anyOf":[{"self":true},{"of":"permanent","controller":"you","commander":true}]} (members in either order).</summary>
    public static bool IsSelfOrCommanderSource(System.Text.Json.JsonElement s)
    {
        if (s.ValueKind != System.Text.Json.JsonValueKind.Object || s.EnumerateObject().Count() != 1 || !s.TryGetProperty("anyOf", out var ao)
            || ao.ValueKind != System.Text.Json.JsonValueKind.Array || ao.GetArrayLength() != 2) return false;
        var canon = ao.EnumerateArray().Select(m => m.ValueKind == System.Text.Json.JsonValueKind.Object
            ? string.Join(",", m.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => p.Name + "=" + p.Value.GetRawText())) : "").OrderBy(x => x, StringComparer.Ordinal).ToArray();
        return canon.SequenceEqual(new[] { "commander=true,controller=\"you\",of=\"permanent\"", "self=true" }.OrderBy(x => x, StringComparer.Ordinal));
    }
    public static bool IsGraveyardCardTargetShape(System.Text.Json.JsonElement s)
    {
        static string? S(System.Text.Json.JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
        return s.ValueKind == System.Text.Json.JsonValueKind.Object && S(s, "of") == "card" && S(s, "mode") == "target" && S(s, "controller") == "you"
               && S(s, "zone") == "graveyard" && s.EnumerateObject().All(p => GraveyardCardTargetFields.Contains(p.Name, StringComparer.Ordinal));
    }
    public static bool IsTriggerTargetShape(System.Text.Json.JsonElement s)
        => s.ValueKind == System.Text.Json.JsonValueKind.Object
           && s.TryGetProperty("of", out var of) && of.ValueKind == System.Text.Json.JsonValueKind.String && of.GetString() == "permanent"
           && s.TryGetProperty("mode", out var md) && md.ValueKind == System.Text.Json.JsonValueKind.String && md.GetString() == "target"
           && s.TryGetProperty("controller", out var ct) && ct.ValueKind == System.Text.Json.JsonValueKind.String && ct.GetString() == "you"
           && s.EnumerateObject().All(p => TriggerTargetFields.Contains(p.Name, StringComparer.Ordinal));
    /// <summary>0.3.42 (v0.28, §1.6): dealsDamage's any-source watcher: `of` any and only `controller` (manifest `amountSource`).</summary>
    public static bool IsAmountSourceShape(System.Text.Json.JsonElement s)
        => s.ValueKind == System.Text.Json.JsonValueKind.Object
           && s.TryGetProperty("of", out var of) && of.ValueKind == System.Text.Json.JsonValueKind.String && of.GetString() == "any"
           && s.EnumerateObject().All(p => AmountSourceFields.Contains(p.Name, StringComparer.Ordinal));
    public static readonly string[] AmountSourceFields = { "controller", "of" };
    public static bool IsWatcherShape(System.Text.Json.JsonElement s, bool b2 = false)
        => s.ValueKind == System.Text.Json.JsonValueKind.Object
           && s.TryGetProperty("of", out var of) && of.ValueKind == System.Text.Json.JsonValueKind.String && of.GetString() == "permanent"
           && s.EnumerateObject().All(p => WatcherSourceFields.Contains(p.Name, StringComparer.Ordinal) || (b2 && WatcherSourceFieldsSince.ContainsKey(p.Name)));

    /// <summary>T1 (ruling 669541a, walkthrough §2.3): Enchantment subtypes that carry rules of their own (Aura: 303.4; Saga 714;
    /// Class 716; Room 709; Case 719; Role 303.7; Background 702.124) would otherwise load as plain enchantments and silently lack
    /// those rules. A card of type Enchantment with one of these is Unimplemented by name. The manifest key `unimplementedSubtypes` is
    /// this table (I12). Shrine and Cartouche carry no rules of their own, so they are not listed.</summary>
    public static string[] DefaultUnimplementedSubtypes => new[] { "Aura", "Background", "Case", "Class", "Role", "Room", "Saga" }; // a property: `Default` is built by a static initializer that runs before later fields

    /// <summary>AE (walkthrough §2.4): shorthand rows that exist only for v0.6+ input. `DslLowering.Sel` skips them, so a
    /// v0.1-v0.5 file using one of these words stays rejected both ways (the lowering cross-check stays equal).</summary>
    /// <summary>0.3.46 (v0.30): the one damage recipient shape with `anyOf`: a player or a planeswalker permanent (manifest
    /// `playerOrPlaneswalker`; INT-5 once per matching recipient).</summary>
    public const string PlayerOrPlaneswalker = "{\"anyOf\":[{\"of\":\"player\"},{\"of\":\"permanent\",\"types\":[\"Planeswalker\"]}],\"of\":\"any\"}";
    public static bool IsPlayerOrPlaneswalkerShape(System.Text.Json.JsonElement v)
    { using var d = System.Text.Json.JsonDocument.Parse(PlayerOrPlaneswalker); return V06Checker.Canon(v) == V06Checker.Canon(d.RootElement); }
    public static readonly (string Position, string Word)[] V06OnlyShorthands =
        { ("attachment", "self"), ("damageRecipient", "opponent"), ("damageRecipient", "player"), ("damageRecipient", "you"),
          ("staticAffected", "equippedCreature"), ("staticAffected", "self"), ("target", "triggerObject"), ("target", "chosenTarget"), ("target", "eachCreatureOpponentsControl"), // G1: Easy Pickings' set and
          ("target", "targetArtifactOrCreatureYouControl"), ("target", "targetCreatureYouControl"),
          ("target", "triggerPlayer"), ("target", "equippedCreature"), ("effectSource", "triggerObject"), ("target", "targetController"), ("target", "movedByPreviousEffect"), ("target", "targetArtifactOrCreature"), ("target", DslVocabulary.TargetArtifactOrEnchantment), ("target", DslVocabulary.TargetCreatureYouDontControl), ("target", DslVocabulary.TargetArtifactEnchantmentOrTappedCreature) }; // 0.3.51 // 0.3.49 // 0.3.46: targetController // 0.3.37   // Concerted Care's target

    public const string ManaPattern = "^(\\{([0-9]+|[WUBRGC])\\})+$";
    /// <summary>D96: ManaPatternHybrid plus {X} (107.3).</summary>
    public const string ManaPatternX = "^(\\{(X|[0-9]+|[WUBRGC]|[WUBRG]/[WUBRG]|2/[WUBRG])\\})+$";
    /// <summary>0.3.38 (v0.27, 107.4e): ManaPattern plus the hybrid symbols ({R/W}, {2/W}). A file before 0.27 is held to ManaPattern.</summary>
    public const string ManaPatternHybrid = "^(\\{([0-9]+|[WUBRGC]|[WUBRG]/[WUBRG]|2/[WUBRG])\\})+$";
    /// <summary>0.3.42 (v0.28, 107.4f, D77): ManaPatternHybrid plus single-colour Phyrexian symbols ({W/P}): a card's or an
    /// Adventure's mana cost and an attackCost's cost only.</summary>
    public const string ManaPatternPhyrexian = "^(\\{([0-9]+|[WUBRGC]|[WUBRG]/[WUBRG]|2/[WUBRG]|[WUBRG]/P)\\})+$";

    public static readonly JsonSerializerOptions ManifestJson = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = null,
    };
}
