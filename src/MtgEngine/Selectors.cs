// Selectors (slice A2, engine 0.3.0): one pure evaluator for v0.6 selectors. It replaces `TeamMatches` (static entries) and
// the chosen-target type checks. I21: evaluation reads an explicit characteristics view that the CALLER computed up to what it
// needs (a layer-N entry passes the controller/types derived through the earlier layers); this file never calls
// EffectHooks.Derived* or LayeredPT (IL-pinned, transitively). A lowered `controller:"you"` means the source's STORED controller.
// Design note: docs/walkthroughs/2026-11-14-a2-selectors-note.md.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

public enum CandidateKind { Permanent, Player, Spell, Card } // I: Card = a card in a library (searched, 701.23)

/// <summary>The characteristics a selector may read (I21). For a player candidate, Controller is the player's own index.
/// E1: Subtypes (layer 4 output, or LKI), Supertypes (printed: Basic, Legendary) and IsToken (111.1) for watcher sources; the
/// callers that predate E1 leave them empty (their positions never carry those fields: the loader has no word for them).</summary>
public readonly record struct CharView(int Controller, IReadOnlyList<string> Types,
    IReadOnlyList<string>? Subtypes = null, IReadOnlyList<string>? Supertypes = null, bool IsToken = false, string? Name = null, // I: Name (search "name")
    IReadOnlyList<string>? Colors = null, // 0.3.21: a spell's colours (costAffected only; Costs builds them from its mana cost, 202.2a)
    bool IsAttacking = false, // 0.3.22: an attacking creature (506.4); only Costs' counted amounts fill it
    int? ManaValue = null, int? Power = null, int? Toughness = null, // 0.3.28
    bool IsCommander = false, // 0.3.36: (see below)
    IReadOnlyCollection<string>? Keywords = null, // 0.3.37: see below
    IReadOnlyList<CharView>? Attached = null, bool AttackedThisTurn = false,
    bool IsBlocking = false, bool? Tapped = null); // D97 (110.5): Tapped = a status, read live; null where the caller doesn't fill it. // 0.3.42 (v0.28, §7): a blocking creature (509.1; declared as a blocker this combat, not removed); PermanentCandidate fills it with IsAttacking. // 0.3.38 (v0.27): declared as an attacker this turn (FullCandidate fills it). 0.3.37 (v0.26, §3.2): the permanents attached to it (their types/subtypes), for `attachedBy`; callers that read `attachedBy` fill it. 0.3.36: the permanent's keywords (layer 6); only the trigger partner view fills them. IsCommander: 0.3.36: a commander object (903.3; CommanderKey); Amounts.PermanentCandidate and equip targets fill it. 0.3.28: `stats` (202.3, 208); only a triggered ability's target view fills them

public readonly record struct Candidate(CandidateKind Kind, int Id, CharView View);

/// <summary>SourceController is the source's stored controller (for a spell's targets: the caster). HostId (AE): the permanent the
/// source is attached to, computed by the caller from state (EffectHooks.HostOf reads ids and zones only, so I21 holds).</summary>
public readonly record struct SelectorContext(int SourceObjectId, int SourceController, int? HostId = null);

public sealed record Selector(
    string? Of, string? Mode, bool Self, string? Relation, string? Controller, bool Other,
    ImmutableArray<string> Types, ImmutableArray<string> NotTypes,
    ImmutableArray<string> Subtypes, ImmutableArray<string> NotSubtypes, ImmutableArray<string> Supertypes,
    ImmutableArray<string> Unhandled,
    bool? Token = null, // E1 (v0.9): true = tokens only, false = nontoken only (111.1)
    ImmutableArray<string> AnyTypes = default, // G1 (v0.14): has at least one of these card types ("artifact or creature")
    ImmutableArray<string> AnySubtypes = default, // I (v0.15): has at least one of these subtypes ("Mountain or Plains card")
    string? Name = null, // I (v0.15): the card's name (201.2)
    ImmutableArray<string> Colors = default, // 0.3.21 (v0.16): has every one of these colours (costAffected: "white spells")
    ImmutableArray<string> AnyColors = default, // 0.3.21 (v0.16): has at least one of these colours ("red or green")
    bool? Attacking = null, // 0.3.22 (v0.17): true = attacking creatures only (506.4; counted cost amounts, "for each attacking creature you control")
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    ImmutableArray<StatTest> Stats = default, // 0.3.28 (v0.21): every test holds ("mana value 2 or 3" = >= 2 and <= 3)
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    ImmutableArray<string> NotSupertypes = default, // 0.3.36 (v0.25): has none of these supertypes ("nonbasic landwalk", 702.14c)
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    bool? Commander = null, // 0.3.36 (v0.25): true = a commander (903.3; "Equip commander", 702.6c)
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    ImmutableArray<string> Keywords = default, // 0.3.36 (v0.25): has each of these keywords ("a creature with deathtouch"; the view's Keywords)
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    Selector? AttachedBy = null, // 0.3.37 (v0.26, §3.2): at least one permanent attached to it matches ("enchanted or equipped")
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    ImmutableArray<Selector> AnyOf = default, // 0.3.37 (v0.26, §3.3): at least one of these characteristic selectors matches ("creature or Vehicle")
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    ImmutableArray<string> AnyKeywords = default, // 0.3.38 (v0.27, §5): has at least one of these keywords (the view's Keywords)
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    ImmutableArray<string> NotKeywords = default, // 0.3.38 (v0.27, §5): has none of these keywords ("doesn't have first strike, ...")
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    bool? Historic = null, // E9a (v0.40, 700.6): true = legendary, an artifact or a Saga (totalManaValue only)
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    bool? AttackedThisTurn = null, // 0.3.38 (v0.27, §5): true = declared as an attacker this turn (508.1; removal from combat keeps it)
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    ImmutableArray<string> State = default, // D97: also "tapped", "untapped" where the view has the status (what a static affects)
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool SharesTypeWithCommander = false)
{
    /// <summary>D110 (105.2c): true: a spell with no colours. Read for spells only (position spellSpent, and a member of its `anyOf`).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public bool? Colorless { get; init; }
    /// <summary>D127 (105.2c): has none of these colours ("nonblack"); a colourless permanent has none of any.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public ImmutableArray<string> NotColors { get; init; }
    /// <summary>D103: "that share a color / a creature type with equipped creature": "color" or "creatureType". The caller, which sees the host, puts its colours or creature
    /// types in this field's place (EquipmentRules.BindHost, I21); read unbound it matches nothing.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public string? SharesWithHost { get; init; }
    /// <summary>D97: every field can be read where the caller fills no status and asks for no commander (cost modifiers, counted costs).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool AllRead => Unhandled.IsEmpty && !SharesTypeWithCommander && SharesWithHost == null && (State.IsDefaultOrEmpty || !State.Any(x => x is "tapped" or "untapped"));
} // 0.3.42 (v0.28, §7): each of "attacking", "blocking" holds (506.4, 509.1); the other `state` values stay unhandled

/// <summary>0.3.28: one `stats` entry: the candidate's stat compared with Value by Op ("&lt;=", "=", "&gt;=").</summary>
public sealed record StatTest(string Stat, string Op, int Value);

public static class Selectors
{
    /// <summary>TEST-ONLY ablation (0.3.42, §7): the `state` attacking/blocking test is ignored.</summary>
    internal static bool TestIgnoreCombatState { get; set => field = EffectHooks.AnewAfter(value); }

    /// <summary>Fields with behaviour in A2. Any other field present is recorded in Unhandled and Matches refuses it.</summary>
    private static readonly HashSet<string> Handled = new(StringComparer.Ordinal)
        { "of", "mode", "self", "relation", "controller", "other", "types", "notTypes", "subtypes", "notSubtypes", "supertypes", "token", "anyTypes", "anySubtypes", "name", "colors", "anyColors", "notColors", "attacking", "stats", "notSupertypes", "commander", "keywords", "attachedBy", "anyOf", "anyKeywords", "notKeywords", "attackedThisTurn", "historic", "colorless" };

    // CR 115.4: "any target" = a creature, a player, a planeswalker or a battle.
    private static readonly string[] AnyTargetPermanentTypes = { "Creature", "Planeswalker", "Battle" };

    /// <summary>0.3.38 (v0.27, §2.6): the placeholder a `{"chosen": kind}` list entry parses to.</summary>
    public const string ChosenPrefix = "@chosen:";

    /// <summary>0.3.38 (§2.6, I21): replace each chosen placeholder with the source object's stored choice (ChosenType for
    /// creatureType, ChosenColor for color). A source with no choice leaves the placeholder, which matches nothing. The caller
    /// passes the two stored choices, so Selectors never sees a game object.</summary>
    internal static bool TestChosenIgnored { get; set => field = EffectHooks.AnewAfter(value); } // TEST-ONLY ablation (0.3.38, rule 5)
    public static Selector BindChosen(Selector s, string? chosenType, string? chosenColor)
    {
        static bool Has(ImmutableArray<string> a) => !a.IsDefaultOrEmpty && a.Any(x => x.StartsWith(ChosenPrefix, StringComparison.Ordinal));
        if (!Has(s.Subtypes) && !Has(s.AnySubtypes) && !Has(s.Colors) && !Has(s.AnyColors)) return s;
        if (TestChosenIgnored) // TEST-ONLY ablation (rule 5): the chosen reference is dropped, so the selector matches any type or colour
        {
            ImmutableArray<string> D(ImmutableArray<string> a) => a.IsDefaultOrEmpty ? a : a.Where(x => !x.StartsWith(ChosenPrefix, StringComparison.Ordinal)).ToImmutableArray();
            return s with { Subtypes = D(s.Subtypes), AnySubtypes = D(s.AnySubtypes), Colors = D(s.Colors), AnyColors = D(s.AnyColors) };
        }
        ImmutableArray<string> B(ImmutableArray<string> a) => a.IsDefaultOrEmpty ? a : a.Select(x =>
            x == ChosenPrefix + "creatureType" && chosenType is { } t ? t
            : x == ChosenPrefix + "color" && chosenColor is { } c ? c : x).ToImmutableArray();
        return s with { Subtypes = B(s.Subtypes), AnySubtypes = B(s.AnySubtypes), Colors = B(s.Colors), AnyColors = B(s.AnyColors) };
    }

    public static Selector Parse(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object) throw new ArgumentException("selector must be a JSON object");
        string? Str(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        bool Bool(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
        ImmutableArray<string> List(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString()
                : x.ValueKind == JsonValueKind.Object && x.TryGetProperty("chosen", out var ch) && ch.ValueKind == JsonValueKind.String
                    ? ChosenPrefix + ch.GetString() : null) // 0.3.38 (§2.6): a placeholder, bound by BindChosen; unbound it matches nothing
                .Where(x => x != null).Select(x => x!).ToImmutableArray()
            : ImmutableArray<string>.Empty;
        ImmutableArray<string> Sub(string k) => List(k).Select(SubtypeTable.Normalize).ToImmutableArray();
        bool combatState = e.TryGetProperty("state", out var stv) && stv.ValueKind == JsonValueKind.Array && stv.GetArrayLength() > 0
            && stv.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String && x.GetString() is "attacking" or "blocking" or "tapped" or "untapped"); // 0.3.42 (§7)
        var unhandled = e.EnumerateObject().Select(p => p.Name).Where(n => !Handled.Contains(n) && !(n == "state" && combatState || n is "sharesTypeWith" or "sharesWithHost")).OrderBy(n => n, StringComparer.Ordinal).ToImmutableArray();
        var sel = new Selector(Str("of"), Str("mode"), Bool("self"), Str("relation"), Str("controller"), Bool("other"),
            List("types"), List("notTypes"), Sub("subtypes"), Sub("notSubtypes"), List("supertypes"), unhandled,
            e.TryGetProperty("token", out var tk) && tk.ValueKind is JsonValueKind.True or JsonValueKind.False ? tk.GetBoolean() : null,
            List("anyTypes"), Sub("anySubtypes"), Str("name"), List("colors"), List("anyColors"),
            e.TryGetProperty("attacking", out var at) && at.ValueKind is JsonValueKind.True or JsonValueKind.False ? at.GetBoolean() : null,
            e.TryGetProperty("stats", out var st) && st.ValueKind == JsonValueKind.Array
                ? st.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).Select(x => new StatTest(
                    x.TryGetProperty("stat", out var a) ? a.GetString() ?? "" : "", x.TryGetProperty("op", out var b) ? b.GetString() ?? "" : "",
                    x.TryGetProperty("value", out var c) && c.TryGetInt32(out int cv) ? cv : 0)).ToImmutableArray()
                : default, // absent: default, omitted from logs (old logs keep their bytes)
            e.TryGetProperty("notSupertypes", out _) ? List("notSupertypes") : default,
            e.TryGetProperty("commander", out var cm) && cm.ValueKind is JsonValueKind.True or JsonValueKind.False ? cm.GetBoolean() : null,
            e.TryGetProperty("keywords", out _) ? List("keywords") : default,
            e.TryGetProperty("attachedBy", out var ab) && ab.ValueKind == JsonValueKind.Object ? Parse(ab) : null,
            e.TryGetProperty("anyOf", out var ao) && ao.ValueKind == JsonValueKind.Array
                ? ao.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).Select(Parse).ToImmutableArray() : default,
            e.TryGetProperty("anyKeywords", out _) ? List("anyKeywords") : default,
            e.TryGetProperty("notKeywords", out _) ? List("notKeywords") : default,
            e.TryGetProperty("historic", out var hi) && hi.ValueKind is JsonValueKind.True or JsonValueKind.False ? hi.GetBoolean() : null,
            e.TryGetProperty("attackedThisTurn", out var att) && att.ValueKind is JsonValueKind.True or JsonValueKind.False ? att.GetBoolean() : null,
            combatState ? List("state") : default,
            Str("sharesTypeWith") == "commander"); // D97: decided beside Matches, which sees no game object (GameEngine.SpellMatches)
        if (e.TryGetProperty("colorless", out var cl) && cl.ValueKind is JsonValueKind.True or JsonValueKind.False) sel = sel with { Colorless = cl.GetBoolean() }; // D110
        if (e.TryGetProperty("notColors", out _)) sel = sel with { NotColors = List("notColors") }; // D127
        return Str("sharesWithHost") is { } sh ? sel with { SharesWithHost = sh } : sel; // D103
    }

    private static readonly Dictionary<string, Dictionary<string, Selector>> ShorthandCache = BuildShorthands();

    private static Dictionary<string, Dictionary<string, Selector>> BuildShorthands()
    {
        var r = new Dictionary<string, Dictionary<string, Selector>>(StringComparer.Ordinal);
        foreach (var (pos, words) in V06Tables.Default.Shorthands)
        {
            var m = new Dictionary<string, Selector>(StringComparer.Ordinal);
            foreach (var (w, json) in words) { using var d = JsonDocument.Parse(json); m[w] = Parse(d.RootElement); }
            r[pos] = m;
        }
        return r;
    }

    /// <summary>The selector a pre-0.6 word stands for in a position (the `v06.selector.shorthands` table), or null.</summary>
    public static Selector? Shorthand(string position, string? word)
        => word != null && ShorthandCache.TryGetValue(position, out var m) && m.TryGetValue(word, out var s) ? s : null;

    /// <summary>Does it ask for more than the plain view of a permanent has: power, toughness, mana value, keywords, what is attached, whether it attacked?</summary>
    internal static bool ReadsMore(Selector s) => !s.Stats.IsDefaultOrEmpty || !s.Keywords.IsDefaultOrEmpty || !s.AnyKeywords.IsDefaultOrEmpty || !s.NotKeywords.IsDefaultOrEmpty || s.AttachedBy != null || s.AttackedThisTurn != null
        || !s.AnyOf.IsDefaultOrEmpty && s.AnyOf.Any(ReadsMore);

    public static bool Matches(Selector s, Candidate c, SelectorContext ctx)
    {
        if (!s.Unhandled.IsEmpty)
            throw new InvalidOperationException($"selector field(s) {string.Join(", ", s.Unhandled)} have no behaviour in engine 0.3.0 (loader should have rejected the card)");
        if (s.Relation != null && s.Relation != "host")
            throw new InvalidOperationException("selector relation (other than host) has no behaviour (loader should have rejected the card)");
        // AE: relation "host" = the permanent the source is attached to (301.5a "equipped creature"), whatever its types (611.3a,
        // DECISIONS 0.3.5 AE: the window before 704.5n unattaches is not observable).
        if (s.Relation == "host" && (c.Kind != CandidateKind.Permanent || ctx.HostId != c.Id)) return false;

        switch (s.Of)
        {
            case null: break;
            case "permanent": if (c.Kind != CandidateKind.Permanent) return false; break;
            case "player": if (c.Kind != CandidateKind.Player) return false; break;
            case "spell": if (c.Kind != CandidateKind.Spell) return false; break;
            case "card": if (c.Kind != CandidateKind.Card) return false; break; // I: a library card
            case "any":
                if (s.Mode == "target" && c.Kind == CandidateKind.Permanent && !AnyTargetPermanentTypes.Any(t => c.View.Types.Contains(t))) return false;
                if (s.Mode == "target" && c.Kind == CandidateKind.Spell) return false;
                break;
            default: throw new InvalidOperationException($"selector of:'{s.Of}' has no behaviour in engine 0.3.0");
        }
        if (s.SharesWithHost != null) return false; // D103: no host, or one without colours or creature types
        if (s.Self && (c.Kind == CandidateKind.Player || c.Id != ctx.SourceObjectId)) return false;
        if (s.Other && c.Kind != CandidateKind.Player && c.Id == ctx.SourceObjectId) return false;
        if ((CardDefinition.TestMultiTypeAblation & CardDefinition.MultiTypeAblation.SelectorFirstTypeOnly) != 0 && c.View.Types is { Count: > 1 } vt)
            c = c with { View = c.View with { Types = new[] { vt[0] } } }; // 0.3.33 TEST-ONLY ablation: the old single-type view
        if (!s.Types.IsEmpty && (c.Kind == CandidateKind.Player || !s.Types.All(t => c.View.Types.Contains(t)))) return false;
        if (!s.NotTypes.IsEmpty && c.Kind != CandidateKind.Player && s.NotTypes.Any(t => c.View.Types.Contains(t))) return false;
        if (!s.AnyTypes.IsDefaultOrEmpty && (c.Kind == CandidateKind.Player || !s.AnyTypes.Any(t => c.View.Types.Contains(t)))) return false; // G1
        // E1: subtypes/supertypes/token read the caller's view (I21). A player has none of them.
        var subs = c.View.Subtypes ?? Array.Empty<string>();
        if (!s.Subtypes.IsEmpty && (c.Kind == CandidateKind.Player || !s.Subtypes.All(t => Changeling.Has(subs, t, c.Kind)))) return false;
        if (!s.NotSubtypes.IsEmpty && c.Kind != CandidateKind.Player && s.NotSubtypes.Any(t => Changeling.Has(subs, t, c.Kind))) return false;
        if (!s.AnySubtypes.IsDefaultOrEmpty && (c.Kind == CandidateKind.Player || !s.AnySubtypes.Any(t => Changeling.Has(subs, t, c.Kind)))) return false; // I
        if (s.Name != null && (c.Kind == CandidateKind.Player || !string.Equals(c.View.Name, s.Name, StringComparison.Ordinal))) return false; // I: 201.2
        var cols = c.View.Colors ?? Array.Empty<string>(); // 0.3.21: a player and a permanent view carry none (costAffected only)
        if (!s.Colors.IsDefaultOrEmpty && (c.Kind == CandidateKind.Player || !s.Colors.All(x => cols.Contains(x)))) return false;
        if (!s.AnyColors.IsDefaultOrEmpty && (c.Kind == CandidateKind.Player || !s.AnyColors.Any(x => cols.Contains(x)))) return false;
        if (!s.NotColors.IsDefaultOrEmpty && (c.Kind == CandidateKind.Player || c.View.Colors == null || s.NotColors.Any(x => cols.Contains(x)))) return false; // D127: a view without colours is never guessed
        var sups = c.View.Supertypes ?? Array.Empty<string>();
        if (!s.Supertypes.IsEmpty && (c.Kind == CandidateKind.Player || !s.Supertypes.All(t => sups.Contains(t)))) return false;
        if (!s.NotSupertypes.IsDefaultOrEmpty && c.Kind != CandidateKind.Player && s.NotSupertypes.Any(t => sups.Contains(t))) return false; // 0.3.36
        if (s.Historic is bool hist && (c.Kind == CandidateKind.Player || hist != (sups.Contains("Legendary") || c.View.Types.Contains("Artifact") || c.View.Subtypes?.Contains("Saga") == true))) return false; // E9a (700.6)
        if (s.Colorless is bool none && (c.Kind != CandidateKind.Spell || c.View.Colors is not { } seen || none != (seen.Count == 0))) return false; // D110 (105.2c): spells only
        if (s.Commander is bool cmd && (c.Kind != CandidateKind.Permanent || c.View.IsCommander != cmd)) return false; // 0.3.36 (903.3)
        if (!s.Keywords.IsDefaultOrEmpty && (c.Kind != CandidateKind.Permanent || c.View.Keywords is not { } vk || !s.Keywords.All(vk.Contains))) return false; // 0.3.36
        // 0.3.38 (v0.27, §5, rule 10): keyword filters read the caller's view (I21); a view without keywords fails (never guessed).
        if (!s.AnyKeywords.IsDefaultOrEmpty && (c.Kind != CandidateKind.Permanent || c.View.Keywords is not { } ak || !s.AnyKeywords.Any(ak.Contains))) return false;
        if (!s.NotKeywords.IsDefaultOrEmpty && (c.Kind != CandidateKind.Permanent || c.View.Keywords is not { } nk || s.NotKeywords.Any(nk.Contains))) return false;
        if (s.AttackedThisTurn is bool atw && (c.Kind != CandidateKind.Permanent || c.View.AttackedThisTurn != atw)) return false; // 0.3.38
        // 0.3.37 (v0.26, §3.3): "creature or Vehicle": one of the alternatives (characteristic fields only) matches.
        if (!s.AnyOf.IsDefaultOrEmpty && !s.AnyOf.Any(a => Matches(a, c, ctx))) return false;
        // 0.3.37 (v0.26, §3.2): "enchanted or equipped": at least one attachment in the caller's view matches (none filled: no match).
        if (s.AttachedBy != null && (c.Kind != CandidateKind.Permanent || c.View.Attached is not { } atts
            || !atts.Any(a => Matches(s.AttachedBy, new Candidate(CandidateKind.Permanent, -1, a), ctx)))) return false;
        if (s.Token is bool tok && (c.Kind != CandidateKind.Permanent || c.View.IsToken != tok)) return false;
        if (s.Attacking is bool atk && (c.Kind != CandidateKind.Permanent || c.View.IsAttacking != atk)) return false; // 0.3.22
        if (!s.State.IsDefaultOrEmpty && !TestIgnoreCombatState) // 0.3.42 (v0.28, §7): an attacking / blocking creature (506.4, 509.1)
            foreach (var st in s.State)
                if (st is "tapped" or "untapped") { if ((c.View.Tapped ?? throw new InvalidOperationException($"selector state '{st}' read without the tapped status")) != (st == "tapped")) return false; }
                else if (c.Kind != CandidateKind.Permanent || !(st == "attacking" ? c.View.IsAttacking : st == "blocking" && c.View.IsBlocking)) return false;
        // 0.3.28 (v0.21): stats read the caller's view (I21); a view without the stat (a player, or a caller that doesn't fill it) fails.
        if (!s.Stats.IsDefaultOrEmpty)
            foreach (var t in s.Stats)
            {
                int? have = t.Stat switch { "manaValue" => c.View.ManaValue, "power" => c.View.Power, "toughness" => c.View.Toughness, _ => null };
                if (c.Kind != CandidateKind.Permanent && c.Kind != CandidateKind.Spell || have is not int h) return false; // D96: a spell's mana value, X counted (202.3e); no trigger with one loads yet. D113: its printed power and toughness
                bool ok = t.Op switch { "<=" => h <= t.Value, ">=" => h >= t.Value, "=" => h == t.Value, _ => false };
                if (!ok) return false;
            }
        switch (s.Controller)
        {
            case null or "any": break;
            case "you": if (c.View.Controller != ctx.SourceController) return false; break;
            case "opponent": if (c.View.Controller == ctx.SourceController) return false; break;
            default: throw new InvalidOperationException($"selector controller:'{s.Controller}' has no behaviour in engine 0.3.0");
        }
        return true;
    }
}
