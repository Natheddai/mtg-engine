using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Text.Json;
// Deterministic plain-English renderer for loaded card definitions (CardFactsView.Text, the `describe` CLI, the menu and
// request sentences of 0.3.39). Every supported node has one template, templates are stable (fixed order, fixed wording,
// numbers in effects as words, costs as Oracle prints them), and a node with no template renders the marker
// `(an ability this text doesn't describe yet)` instead of an enum name or a placeholder (ruling 72e517c §2, D74).
// The text says what the engine does: it reads the loaded definition, never the Oracle text. No engine state, no randomness.
namespace MtgEngine;

public static class Describe
{
    public sealed record CardText(string Id, string Name, string Outcome, string Text);

    /// <summary>0.3.39 (ruling 72e517c §2): printed wherever a part has no template. CardTextCoverageTests fails on it.</summary>
    public const string Marker = "(an ability this text doesn't describe yet)";

    /// <summary>0.3.39: which slot of a definition a line of its text renders (walkthrough 2026-12-12 §4.2).</summary>
    public enum PartKind { EntersTapped, Enchant, Keyword, SelfCostModifier, Static, CostModifier, IntrinsicMana, Produces, Replacement, Trigger, Spell, Activated, RuleStatic, AlternativeCost, AttachOnlyTo, Sneak }
    public readonly record struct AbilityRef(PartKind Kind, int Index)
    {
        public override string ToString() => Kind switch
        {
            PartKind.EntersTapped => "enters tapped", PartKind.AttachOnlyTo => "attach only to", PartKind.Enchant => "enchant", PartKind.Keyword => $"keyword {Index}", PartKind.SelfCostModifier => "self cost modifier",
            PartKind.Static => $"static {Index}", PartKind.CostModifier => $"cost modifier {Index}", PartKind.IntrinsicMana => "intrinsic mana",
            PartKind.Produces => "produces", PartKind.Replacement => $"replacement {Index}", PartKind.Trigger => $"trigger {Index}",
            PartKind.Spell => "spell", PartKind.Sneak => "sneak", PartKind.AlternativeCost => "alternative cost", PartKind.RuleStatic => $"rule static {Index}", _ => $"activated {Index}",
        };
    }

    /// <summary>TEST-ONLY ablation (CardTextCoverageTests): the activated abilities' lines are left out. Never set by engine code.</summary>
    internal static bool TestActivatedPartsOff { get; set; }

    /// <summary>Render one loaded card definition. Never throws for loader output.</summary>
    public static string Card(CardDefinition def, CardDatabase? db = null)
    {
        var lines = new List<string> { Header(def) };
        if (!def.Supported)
        {
            lines.Add("Unsupported: " + (def.UnsupportedReason ?? "unsupported"));
            return string.Join("\n", lines);
        }
        foreach (var p in Parts(def, db)) lines.Add(p.Text);
        if (def.PrepareId is { } spell && db != null && db.TryGet(spell, out var ps) && ps != null) lines.Add(Card(ps, db)); // D119 (723.1): its prepare spell, below
        return string.Join("\n", lines);
    }

    /// <summary>0.3.39: the lines of a supported definition's text, each with the slot it renders, in printed order. Card joins
    /// their strings (one code path).</summary>
    public static IReadOnlyList<(AbilityRef Ref, string Text)> Parts(CardDefinition def, CardDatabase? db = null)
    {
        var o = new List<(AbilityRef, string)>();
        if (def.EntersTapped) o.Add((new(PartKind.EntersTapped, 0), $"{def.Name} enters the battlefield tapped."));
        if (Auras.IsAura(def)) o.Add((new(PartKind.Enchant, 0), "Enchant " + Noun(ParseSelector(def.EnchantSelector!), false))); // D98 (702.5a)
        if (def.AttachOnlyTo is { } only) o.Add((new(PartKind.AttachOnlyTo, 0), $"{def.Name} can be attached only to {ANoun(ParseSelector(only), false)}.")); // D103 (301.5b)
        if (def.SneakCost != null) o.Add((new(PartKind.Sneak, 0), $"Sneak {def.SneakCost}")); // D114 (702.190a)
        var kws = def.Keywords ?? new List<string>();
        for (int i = 0; i < kws.Count; i++) o.Add((new(PartKind.Keyword, i), KeywordSentence(def, kws[i])));
        var printedCm = Costs.PrintedModifiers(def); // I11: cost modifiers are read through Costs (0.3.39)
        if (def.FreeWithCommander) o.Add((new(PartKind.AlternativeCost, 0), "If you control a commander, you may cast this spell without paying its mana cost.")); // E9a (118.9)
        if (printedCm.Self is { } scm) o.Add((new(PartKind.SelfCostModifier, 0), SelfCostSentence(scm, "spell", "cast", def.Name)));
        if (def.Statics != null)
            for (int i = 0; i < def.Statics.Count; i++) o.Add((new(PartKind.Static, i), StaticSentence(def, def.Statics[i], db)));
        for (int i = 0; i < printedCm.Statics.Count; i++) o.Add((new(PartKind.CostModifier, i), CostModifierSentence(def, printedCm.Statics[i])));
        if (def.RuleStatics != null) // 0.3.42 (D77)
            for (int i = 0; i < def.RuleStatics.Count; i++) o.Add((new(PartKind.RuleStatic, i), RuleStaticSentence(def.RuleStatics[i], def.Name)));
        // H1 (0.3.15, walkthrough 2026-11-27 §5): basic land types print their intrinsic mana as Oracle reminder text, in printed
        // order ("({T}: Add {R} or {W}.)"); a folded spelled-out copy is not printed twice; any other printed mana ability is.
        var basicColors = (def.Types ?? new List<string>()).Contains("Land", StringComparer.OrdinalIgnoreCase)
            ? (def.Subtypes ?? new List<string>()).Select(EffectHooks.BasicLandTypeColor).Where(c => c != null).Select(c => ManaLetter(c!.Value)).Distinct().ToList()
            : new List<string>();
        if (basicColors.Count > 0) o.Add((new(PartKind.IntrinsicMana, 0), "({T}: Add " + OrList(basicColors) + ".)"));
        if (def.Produces.HasValue && !def.ProducesIsIntrinsic) o.Add((new(PartKind.Produces, 0), "{T}: Add " + ManaLetter(def.Produces.Value) + "."));
        if (def.Replacements != null)
            for (int i = 0; i < def.Replacements.Count; i++) if (!Planeswalkers.IsIntrinsic(def.Replacements[i]) && !Sagas.IsIntrinsic(def.Replacements[i])) o.Add((new(PartKind.Replacement, i), ReplacementSentence(def, def.Replacements[i], db)));
        var trs = def.Triggers ?? new List<TriggerDef>();
        for (int i = 0; i < trs.Count; i++)
        {
            int to = i; // D118: "II, III — ...": chapters that follow each other and say the same are printed as one, under the first
            while (trs[i].Chapter > 0 && to + 1 < trs.Count && trs[to + 1].Chapter == trs[to].Chapter + 1 && TriggerWhat(def, trs[to + 1], db) == TriggerWhat(def, trs[i], db)) to++;
            string own = TriggerSentence(def, trs[i], db);
            o.Add((new(PartKind.Trigger, i), to == i ? own : string.Join(", ", trs.Skip(i).Take(to - i + 1).Select(t => Sagas.Roman(t.Chapter))) + own[own.IndexOf(" — ", StringComparison.Ordinal)..]));
            i = to;
        }
        if (def.IsSpell || def.Effect is CardEffect.CopyPermanent or CardEffect.CopySpell)
        {
            var ss = SpellSentence(def, db);
            if (!string.IsNullOrEmpty(ss)) o.Add((new(PartKind.Spell, 0), ss));
        }
        if (!TestActivatedPartsOff && def.Activated != null)
            foreach (var a in def.Activated) o.Add((new(PartKind.Activated, a.Index), ActivatedSentence(def, a, db)));
        if (Auras.IsAura(def)) return o.Select(p => (p.Item1, EnchantedWords(def, p.Item2))).ToList();
        if (def.Activated?.Any(a => ClassLevels.Gives(a) != null) == true) return o.OrderBy(p => LevelOfPart(def, p.Item1)).ToList(); // D109: as printed, each level's abilities under its bar
        return o;
    }
    /// <summary>D109: where a part of a Class stands: twice its level, a bar just before the abilities under it.</summary>
    private static int LevelOfPart(CardDefinition def, AbilityRef r) => r.Kind switch
    {
        PartKind.Activated when ClassLevels.Gives(def.Activated![r.Index]) is int n => 2 * n - 1,
        PartKind.Trigger => 2 * Math.Max(1, def.Triggers![r.Index].AtLevel),
        PartKind.Static => 2 * (ClassLevels.LevelOf(def.Statics![r.Index].WhileCond) ?? 1),
        PartKind.RuleStatic => 2 * (ClassLevels.LevelOf(def.RuleStatics![r.Index].While) ?? 1),
        _ => 2,
    };

    /// <summary>303.4: an Aura's host is "enchanted [thing]", an Equipment's "equipped creature" (the one host relation renders the latter).</summary>
    private static string EnchantedWords(CardDefinition def, string text)
    {
        var s = ParseSelector(def.EnchantSelector!);
        string thing = L(s.Types).IsEmpty ? "permanent" : s.Types[^1].ToLowerInvariant();
        return text.Replace("equipped creature", "enchanted " + thing, StringComparison.Ordinal).Replace("Equipped creature", "Enchanted " + thing, StringComparison.Ordinal);
    }

    /// <summary>Describe every card in DSL JSON (a doc or single card). Testable core.</summary>
    public static string RunJson(string dslJson)
    {
        var cards = new List<CardText>();
        try
        {
            var db = DslLoader.LoadFromJson(dslJson);
            foreach (var def in db.All)
                cards.Add(new CardText(def.Id, def.Name,
                    def.Supported ? "supported" : "unsupported", Card(def, db)));
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["engine"] = EngineVersion.Current,
                ["dsl"] = DslVersion.Supported,
                ["outcome"] = "fail",
                ["reason"] = ex.Message,
                ["cards"] = new List<object>(),
            }, new JsonSerializerOptions { WriteIndented = true });
        }
        var doc = new Dictionary<string, object>
        {
            ["engine"] = EngineVersion.Current,
            ["dsl"] = DslVersion.Supported,
            ["outcome"] = "ok",
            ["cards"] = cards.Select(c => new Dictionary<string, string>
            {
                ["card"] = c.Id, ["name"] = c.Name,
                ["outcome"] = c.Outcome, ["text"] = c.Text,
            }).ToList(),
        };
        return JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>CLI entry: describe &lt;file&gt;. Prints the report; 0 ok, 1 file-level failure.</summary>
    public static int RunFile(string path)
    {
        string json;
        try { json = System.IO.File.ReadAllText(path); }
        catch (Exception ex)
        {
            Console.WriteLine("{\"outcome\":\"fail\",\"reason\":\"read: " + ex.Message + "\"}");
            return 1;
        }
        string report = RunJson(json);
        Console.WriteLine(report);
        using var doc = JsonDocument.Parse(report);
        return doc.RootElement.GetProperty("outcome").GetString() == "ok" ? 0 : 1;
    }

    // ================================================================== activated abilities (walkthrough §2.1)

    /// <summary>0.3.39: one activated ability as a player reads it: `[From your hand — ][Equip ]costs: effects.[ restrictions]`.
    /// <paramref name="name"/> is the object's name for self references (default: the definition's).</summary>
    public static string ActivatedSentence(CardDefinition def, ActivatedDef a, CardDatabase? db = null, string? name = null)
    {
        name ??= def.Name;
        var costs = CostParts(a.Costs, name);
        if (ClassLevels.Gives(a) is int lvl) return $"{string.Join(", ", costs)}: Level {lvl}"; // D109 (717.2a): the rest is what a level bar means
        bool equip = a.Keyword == "equip";
        string label = "";
        if (equip)
        {
            var quality = a.Effects.Select(e => e.TargetQuality).FirstOrDefault(q => q != null);
            label = "Equip " + (quality != null ? EquipQualityLabel(ParseSelector(quality)) + " " : "");
        }
        string costText = costs.Count == 0 ? "{0}" : string.Join(", ", costs);
        string head = (a.Zone == "hand" ? "From your hand — " : "") + label + costText + ": ";
        var sentences = a.Modal is { } modal ? new List<string> { ModesText(def, modal, db) } : EffectSentences(a.Effects, name, db, null, null);
        var tail = new List<string>();
        if (a.Timing == "sorcery") tail.Add("Activate only as a sorcery.");
        if (a.OncePerTurn) tail.Add("Activate only once each turn.");
        if (a.IfControlsDef != null) tail.Add($"Activate only if you control {DefNoun(a.IfControlsDef, db)}.");
        if (a.IfControlsCommander) tail.Add("Activate only if you control your commander.");
        if (a.IfCondV06 != null) tail.Add((CondIsStep(a.IfCondV06) ? "Activate only " : "Activate only if ") + CondPhrase(a.IfCondV06) + ".");
        if (Costs.PrintedModifier(a) is { } scm) tail.Add(SelfCostSentence(scm, "ability", "activate", name));
        return head + string.Join(" ", sentences.Concat(tail));
    }

    /// <summary>0.3.39: one triggered ability of <paramref name="def"/> as a sentence (the card text's line).</summary>
    public static string TriggerText(CardDefinition def, TriggerDef t, CardDatabase? db = null) => TriggerSentence(def, t, db);

    /// <summary>D102: one replacement ability of <paramref name="def"/>; the clause of one effect (null: no template); a colour letter's name.</summary>
    internal static string ReplacementText(CardDefinition def, ReplacementDef r, CardDatabase? db)
        => r.ChooseKind is { } k ? $"As {def.Name} enters, choose a {(k == "creatureType" ? "creature type" : k)}." // 614.1c
            : ReplacementSentence(def, r, db);
    internal static string? EffectText(AbilityEffect e, string name, CardDatabase? db, string? targetSpec) => EffectClause(e, name, db, targetSpec, "object");
    internal static string ColorName(string letter) => ColorWord(letter);
    internal static bool IsColorLetter(string s) => s is "W" or "U" or "B" or "R" or "G";
    internal static string AnyOf(List<string> nouns) => OrList(nouns);
    /// <summary>D121: one effect of a list as the question "you may ...", or null where it has no template.</summary>
    internal static string? MayText(AbilityEffect e, string name, CardDatabase? db)
        => EffectClause(e with { Optional = false }, name, db, null, "object") is not { } c || c.Contains(Marker, StringComparison.Ordinal) ? null : c.StartsWith("you may ", StringComparison.Ordinal) ? c : MayClause(c, name);
    internal static string ManaText(ManaColor c) => ManaLetter(c);
    /// <summary>D121: what a chosen target's word and quality name, without "target": "creature you control", "legendary creature you control", "creature, planeswalker or player".</summary>
    internal static string TargetNoun(string word, string? quality)
    {
        if (word == "targetPermanent" && quality != null) return Bare(TargetPhrase(quality));
        if (word == "targetCreatureYouControl" && quality != null) return Noun(Creature(ParseSelector(quality)) with { Controller = "you" }, false);
        return word switch
        {
            "targetAny" => "creature, planeswalker or player", "targetPlayer" => "player", "targetOpponent" => "opponent", "targetSpell" => "spell on the stack",
            "targetArtifact" => "artifact", "targetEnchantment" => "enchantment",
            _ => SubjectOf(word, null, "", null, quality).Word is { } w ? Bare(w) : "legal target",
        };
        static Selector Creature(Selector s) => L(s.Types).IsEmpty && L(s.AnyTypes).IsEmpty && L(s.AnyOf).IsEmpty ? s with { Types = ImmutableArray.Create("Creature") } : s;
        static string Bare(string phrase) => phrase.StartsWith("another target ", StringComparison.Ordinal) ? "other " + phrase["another target ".Length..] : phrase.StartsWith("target ", StringComparison.Ordinal) ? phrase["target ".Length..] : phrase;
    }

    /// <summary>0.3.39: a granted activated ability's text (113.10), the same function as a printed one, with "this creature" as
    /// its source's name.</summary>
    private static string GrantedText(GrantedAbility g, CardDatabase? db, string self = "this creature")
    {
        var src = new CardDefinition("", self, "", null, null, null, "");
        if (g.Trigger != null) return TriggerSentence(src, g.Trigger, db);
        if (g.Activated != null) return ActivatedSentence(src, g.Activated, db, self);
        return Marker;
    }

    private static List<string> CostParts(AbilityCosts c, string name)
    {
        var l = new List<string>();
        if (c.Mana != null) l.Add(c.Mana.ToString());
        if (c.Tap) l.Add("{T}");
        if (c.Untap) l.Add("{Q}");
        if (c.Exert) l.Add($"Exert {name}"); // E10
        if (c.PayLife > 0) l.Add($"Pay {c.PayLife} life");
        if (c.Loyalty is int loyalty) l.Add(Planeswalkers.Symbol(loyalty)); // D107 (606.2)
        if (c.RemoveNamed is { } rn) l.Add(rn.Count == 1 ? $"Remove a {rn.Name} counter from {name}" : $"Remove {NumberWord(rn.Count)} {rn.Name} counters from {name}");
        if (c.RemoveXKind is { } rx) l.Add($"Remove X {(rx == "p1p1" ? "+1/+1" : rx)} counters from {name}"); // D102
        if (c.RemoveP1P1 > 0) l.Add(c.RemoveP1P1 == 1 ? $"Remove a +1/+1 counter from {name}" : $"Remove {NumberWord(c.RemoveP1P1)} +1/+1 counters from {name}");
        if (c.DiscardSelf) l.Add($"Discard {name}");
        if (c.DiscardCount > 0) l.Add(c.DiscardCount == 1 ? "Discard a card" : $"Discard {NumberWord(c.DiscardCount)} cards");
        if (c.SacrificeSelf) l.Add($"Sacrifice {name}");
        if (c.ExileSelf) l.Add($"Exile {name}"); // D109
        if (c.SacrificeSelector != null && c.SacrificeCount > 1) l.Add($"Sacrifice {NumberWord(c.SacrificeCount)} {Noun(ParseSelector(c.SacrificeSelector), true, false)}"); // E8a row 5
        else if (c.SacrificeSelector != null) { var n = Noun(ParseSelector(c.SacrificeSelector), false, false); l.Add($"Sacrifice {Article(n)} {n}"); } // 0.3.49 (v0.33)
        return l;
    }

    /// <summary>"Equip legendary creature", "Equip commander", "Equip Human" (702.6c).</summary>
    private static string EquipQualityLabel(Selector q)
    {
        if (q.Commander == true) return "commander";
        var w = L(q.Supertypes).Select(x => x.ToLowerInvariant()).Concat(L(q.Subtypes)).ToList();
        if (L(q.Subtypes).IsEmpty) w.Add("creature");
        return string.Join(" ", w);
    }

    /// <summary>The effects of an ability as sentences: mana effects that follow each other join ("Add {R}{G}"); a second effect
    /// is its own sentence unless it runs only "if you do".</summary>
    private static List<string> EffectSentences(IReadOnlyList<AbilityEffect> effects, string name, CardDatabase? db, string? targetSpec, string? eventKind)
    {
        var out_ = new List<string>();
        for (int i = 0; i < effects.Count; i++)
        {
            var e = effects[i];
            if (e.Effect == CardEffect.MoveZoneTo && e.Word == ZoneReturnWords.MovedByPreviousEffect && e.Until == "sourceLeaves") continue; // 0.3.49: said by the exile ("until ... leaves")
            if (e.Effect == CardEffect.ChooseWord && i + 1 < effects.Count && effects[i + 1].Word == GameEngine.PreventChosenColor) continue; // D101: "the color of your choice" says it
            string clause; var extra = new List<string>();
            if (e.Effect == CardEffect.AddMana)
            {
                var run = new List<AbilityEffect> { e };
                while (i + 1 < effects.Count && effects[i + 1].Effect == CardEffect.AddMana && IsFixedMana(e) && IsFixedMana(effects[i + 1])
                       && !effects[i + 1].Optional && !effects[i + 1].IfYouDid) run.Add(effects[++i]);
                clause = ManaClause(run, extra, name, db);
            }
            else clause = EffectClause(e, name, db, targetSpec, eventKind) ?? Marker;
            if (e is { Word: "target", TargetQuality: { } again } && effects.Take(i).Any(x => x.Word == "target" && x.TargetQuality == again)) clause = clause.Replace(TargetPhrase(targetSpec ?? again), "it", StringComparison.Ordinal); // D132: one target, chosen once
            if (clause != Marker && e.If is { } cond) clause = IfText(cond, name) is { } it ? it + ", " + clause : Marker; // 0.3.51 (v0.35, 608.2c)
            if (clause != Marker && e.Optional) clause = MayClause(clause, name);
            string s = clause == Marker ? Marker : e.IfYouDid && out_.Count > 0 ? "If you do, " + clause + "."
                : e.IfYouDidNot && out_.Count > 0 ? "If you don't, " + clause + "." : Cap(clause) + "."; // 0.3.46 (v0.30, INT-49)
            out_.Add(s);
            out_.AddRange(extra);
        }
        return out_;
    }

    /// <summary>0.3.51 (v0.35, 608.2c): an effect's own condition, "if it's an artifact creature", "if that creature's power is at least
    /// the greatest power among creatures"; null when it has no template.</summary>
    private static string? IfText(EffectCondition c, string name)
    {
        string? Amt(ComputedAmount? a, int n)
        {
            if (a == null) return NumberWord(n);
            var t = AmountTail(a, name);
            return t == Marker ? null : t[5..^1];
        }
        if (c.Kind == "resultBeats") return $"if the result is greater than the damage dealt or the result is {c.RightN} or more"; // E10
        if (c.Kind == ModesShape.GiftPromised) return "if the gift was promised";
        if (c.Kind == "enduringStory") return "if you have an enduring story"; // E10
        if (c.Kind == UpToOne.ControlsEach) return "then if you control " + AndList(ParseSelector(c.Selector!).Types.Select(t => $"{Article(t.ToLowerInvariant())} {t.ToLowerInvariant()}").ToList()); // D108
        if (c.Kind == "is" && c.Selector != null) return "if it's " + ANoun(ParseSelector(c.Selector), false);
        if (c.Kind == "compare" && c.Op == "atLeast" && Amt(c.Left, c.LeftN) is { } l && Amt(c.Right, c.RightN) is { } r) return $"if {l} is at least {r}";
        return null;
    }
    /// <summary>0.3.51 (v0.35, 706.3a): a results table's rows, "1-9 | You gain 1 life." each; null when a row has no template.</summary>
    private static string? RowsText(ImmutableArray<DiceRow> rows, string name, CardDatabase? db, string? targetSpec, string? eventKind)
    {
        var parts = new List<string>();
        foreach (var r in rows)
        {
            var s = EffectSentences(r.Effects, name, db, targetSpec, eventKind);
            if (s.Contains(Marker)) return null;
            parts.Add((r.Max is int m ? (m == r.Min ? $"{r.Min}" : $"{r.Min}-{m}") : $"{r.Min}+") + " | " + string.Join(" ", s));
        }
        string all = string.Join(" ", parts);
        return all[..^1];
    }

    private static bool IsFixedMana(AbilityEffect e) => e.Color != null && e.Choice == null && !e.FromCommanderIdentity && e.Combinations == null && e.Mix == null && e.SpendOnlyActivate == null
        && e.CouldProduce == null && e.SpendOnlyCast == null && e.RiderSpentOn == null && e.Amount == null;

    private static string ManaClause(List<AbilityEffect> run, List<string> extra, string name, CardDatabase? db)
    {
        var e = run[0];
        string clause;
        if (run.All(IsFixedMana)) clause = "add " + string.Concat(run.Select(x => string.Concat(Enumerable.Repeat(ManaLetter(x.Color!.Value), Math.Max(1, x.Value)))));
        else if (e.FromCommanderIdentity) clause = "add one mana of any color in your commander's color identity";
        else if (e.Combinations is { } cb) clause = "add " + OrList(cb.Select(c => string.Concat(c.Select(ManaLetter))).ToList());
        else if (e.Mix is { } mx)
            clause = $"add {(e.Amount == null ? NumberWord(e.Value) : "X")} mana in any combination of {(mx.Length == 5 ? "colors" : AndList(mx.Select(ManaLetter).ToList()))}" + (e.Amount is null or { Kind: "x" } ? "" : $", where {AmountTail(e.Amount, name)[..^1]}");
        else if (e.CouldProduce != null) clause = "add one mana of any color that " + Noun(ParseSelector(e.CouldProduce), true) + " could produce";
        else if (e.Amount is { Kind: "count", Of: { } per } && e.Choice is { Length: 5 }) // E10 (Three Tree City)
            clause = $"choose a color and add an amount of mana of that color equal to the number of {Noun(per, true)}";
        else if (e.Amount != null) return Marker;
        else if (e.Choice is { } ch)
        {
            bool all = new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green }.All(ch.Contains);
            string colors = all ? "any color" : OrList(ch.Select(ManaLetter).ToList());
            clause = e.Value <= 1 ? (all ? "add one mana of any color" : "add " + colors)
                : $"add {NumberWord(e.Value)} mana of {(all ? "any one color" : "one color: " + colors)}";
        }
        else if (e.Color is { } col) clause = "add " + string.Concat(Enumerable.Repeat(ManaLetter(col), Math.Max(1, e.Value)));
        else return Marker;
        if (e.KeepMana) extra.Add("Until end of turn, you don't lose this mana as steps and phases end."); // E10 (500.5)
        if (e.SpendOnlyCast != null || e.SpendOnlyActivate != null)
            extra.Add("Spend this mana only to " + string.Join(" or ", new[] { e.SpendOnlyCast is { } sc ? "cast " + Noun(ParseSelector(sc), true, false) : null, e.SpendOnlyActivate is { } sa ? "activate abilities of " + AbilitySourceNoun(sa) : null }.Where(x => x != null)) + ".");
        if (e.RiderSpentOn != null && e.RiderKeyword != null)
            extra.Add($"If that mana is spent on {ANoun(ParseSelector(e.RiderSpentOn), false)}, that spell gains {KeywordPhrase(e.RiderKeyword)} until end of turn.");
        if (RiderText(e, name, db) is { } rider) extra.Add(rider); // D97
        return clause;
    }

    /// <summary>"Dragons", "creatures": the permanents whose abilities restricted mana may activate (106.6).</summary>
    private static string AbilitySourceNoun(string selector)
    {
        var s = ParseSelector(selector); var kinds = L(s.Subtypes).Concat(L(s.AnySubtypes)).ToList();
        return kinds.Count == 1 && L(s.Types).IsEmpty && L(s.AnyTypes).IsEmpty ? Plural(kinds[0]) : Noun(s, true, false);
    }

    /// <summary>0.3.46 (v0.30, D81): an effect list as its sentences, lower-case start and no final full stop (the caller ends it).</summary>
    internal static string? ListText(ImmutableArray<AbilityEffect> list, string name, CardDatabase? db, string? targetSpec, string? eventKind)
    {
        if (PumpAndKeyword.Is(list) && targetSpec != null) return $"{TargetPhrase(targetSpec)} gets {PumpPT(list[0])} and gains {KeywordPhrase(list[1].Keyword!)} until end of turn"; // D109
        var s = EffectSentences(list, name, db, targetSpec, eventKind);
        if (s.Contains(Marker)) return null;
        string all = string.Join(" ", s);
        return (all.StartsWith(name, StringComparison.Ordinal) ? all[0] : char.ToLowerInvariant(all[0])) + all[1..^1]; // 0.3.53: a name keeps its capital
    }

    /// <summary>D100: "a Dwarf spell"; " with mana value 5 or less", " with mana value less than or equal to that damage".</summary>
    private static string CastFreeText(AbilityEffect e) => $"cast {CastFreeNoun(e)} from your hand{CastFreeLimit(e)} without paying its mana cost";
    private static string CastFreeNoun(AbilityEffect e)
        => e.GroupSelector is { } g && Noun(EffectHooks.ParseSelectorCached(g), false) is var n ? Article(n) + " " + n : "a spell";
    private static string CastFreeLimit(AbilityEffect e)
        => e.Amount == null && e.Value == int.MaxValue ? ""
            : e.Amount?.Kind == "eventAmount" ? $" with mana value {(e.Word == "=" ? "" : "less than or ")}equal to that damage"
            : $" with mana value {(e.Amount != null ? "X" : e.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))}{(e.Word == "=" ? "" : " or less")}";

    /// <summary>"you may draw a card"; "you may have Vrondiss deal one damage to itself" (603.5).</summary>
    private static string MayClause(string clause, string name)
    {
        if (clause.StartsWith("you ", StringComparison.Ordinal)) return "you may " + clause[4..];
        if (clause.StartsWith(name + " deals ", StringComparison.Ordinal)) return $"you may have {name} deal " + clause[(name.Length + 7)..];
        if (clause.StartsWith("its controller searches ", StringComparison.Ordinal)) return "its controller may search " + clause["its controller searches ".Length..]; // 0.3.53
        return "you may " + clause;
    }

    private static string CounterName(string? kind) => kind is null or "p1p1" ? "+1/+1" : kind;

    /// <summary>0.3.39: one effect's clause (lower-case start, no full stop), or null when it has no template. The one function for
    /// activated, granted and triggered effects (I9). <paramref name="eventKind"/> names who "that player" is for a triggered
    /// damage to the trigger's player.</summary>
    private static string? EffectClause(AbilityEffect e, string name, CardDatabase? db, string? targetSpec, string? eventKind)
    {
        if (e.Unless is { } u) // 118.12a
            return EffectClause(e with { Unless = null }, name, db, targetSpec, eventKind) is { } does
                ? $"{does} unless that player pays {u.Mana ?? "{X}, where " + AmountTail(u.Generic!, name)[..^1]}" : null;
        if (e.Word == DescribedTargets.Target) targetSpec ??= e.TargetQuality; // D127: an ability's or a spell's own
        string? here = e.Word == DescribedTargets.Self ? name : e.Word == DescribedTargets.Target && targetSpec != null ? TargetPhrase(targetSpec) : null;
        string amount = e.Amount != null ? "X" : NumberWord(e.Value);
        // E10: "that many", "the result" (603.2, 706.2)
        if (e.Amount?.Kind == "eventAmount" && e.Effect == CardEffect.CastFree) return CastFreeText(e); // D100: "that damage"
        if (e.Amount?.Kind == "eventAmount" && e.Effect == CardEffect.DrawCards) return "draw that many cards";
        if (e is { Amount.Kind: "eventAmount", Effect: CardEffect.CreateToken, TokenId: { } many } && e.Word != "targetController") return CreateThatMany(many, e.Tapped, db);
        if (e.Effect == CardEffect.AddCounters && e.Amount?.Kind == "eventAmount") return $"put that many {CounterName(e.CounterKind)} counters on {(e.Word == "self" ? name : "that creature")}";
        if (e.Effect == CardEffect.AddCounters && e.Word == "self" && e.Amount == null && e.CounterKind is not (null or "p1p1"))
            return $"put {(e.Value == 1 ? "a" : NumberWord(e.Value))} {CounterName(e.CounterKind)} counter{(e.Value == 1 ? "" : "s")} on {name}";
        if (e.Effect == CardEffect.Pump && e.Word == "equippedCreature") return $"equipped creature gets {PumpPT(e)} until end of turn";
        if (e.Effect == CardEffect.MoveZoneTo && e.Word == DslVocabulary.TargetCardInGraveyard)
        {
            var g = ParseSelector(e.GroupSelector!);
            string kind = g.Types.IsDefaultOrEmpty && g.AnyTypes.IsDefaultOrEmpty ? "card" : string.Join(" or ", (g.Types.IsDefaultOrEmpty ? g.AnyTypes : g.Types).Select(t => t.ToLowerInvariant())) + " card";
            return $"exile target {kind} from {(g.Controller == "you" ? "your graveyard" : g.Controller == "opponent" ? "an opponent's graveyard" : "a graveyard")}";
        }
        if (e.Effect == CardEffect.PreventDamageShield && e.Word == GameEngine.PreventChosenColor) return "prevent all damage that sources of the color of your choice would deal this turn"; // D101
        if (e.Effect == CardEffect.PreventDamageShield && e.Word == "youAndGroup") return "prevent all combat damage that would be dealt this turn to you and creatures you control";
        if (e.Effect == CardEffect.MustBlock) return "all creatures your opponents control able to block that creature this turn do so";
        if (e.Effect == CardEffect.GrantKeyword && e.Word == "you") return "you gain hexproof until end of turn";
        if (e.Effect == CardEffect.DoubleCounters) return "double the number of +1/+1 counters on that creature";
        if (e.Effect == CardEffect.DiscardHand) return "discard your hand";
        if ((UpToOne.Text(e) ?? EachPlayerChoice.Text(e) ?? LibraryDepth.Text(e) ?? Hideaway.Text(e) ?? Monarch.Text(e) ?? StackCopies.Text(e) ?? AttackDuties.Text(e, name) ?? Sagas.Text(e) ?? Prepared.Text(e, name)) is { } d108) return d108; // D108, D109
        if (e.Effect == CardEffect.DestroyGroup && e.Word == "targets") return "destroy up to X target artifacts and/or enchantments"; // D96
        if (e.Take is { } take) return RevealText(e, take);
        string? tail = e.Amount is { Kind: not "x" } ? AmountTail(e.Amount, name) : null;
        if (tail == null && (e.PowerAmount ?? e.ToughnessAmount) is { Kind: "diceResult" } dra) tail = AmountTail(dra, name); // 0.3.51: "X is the result"
        string? c = e.Effect switch
        {
            CardEffect.DrawCards => e.Amount != null ? "draw X cards" : e.Value == 1 ? "draw a card" : $"draw {NumberWord(e.Value)} cards",
            CardEffect.GainLife when e.Word == "targetController" => $"its controller gains {LifeAmount(e)} life", // 0.3.46 (INT-48)
            CardEffect.GainLife => $"you gain {LifeAmount(e)} life",
            CardEffect.Sacrifice when GameEngine.IsPlayerSacrifice(e) => "that player sacrifices a permanent of their choice", // E9b (701.21a)
            CardEffect.Sacrifice when e.Word == "self" => $"sacrifice {name}", // 0.3.46 (v0.30): in an effect list
            CardEffect.MoveZoneTo when e.Word == "chosen" && e.GroupSelector != null => e.Destination == Zone.Hand // 0.3.48 (608.2c): a chosen permanent
                ? $"return {Article(Noun(ParseSelector(e.GroupSelector), false))} {Noun(ParseSelector(e.GroupSelector), false)} to its owner's hand" : null,
            CardEffect.MoveZoneTo when e.Word == ZoneReturnWords.GraveyardCard => e.Destination == Zone.Battlefield // 0.3.49 (v0.33, D84)
                ? $"return target {GraveyardNoun(e, targetSpec)} from your graveyard to the battlefield" : e.Destination == Zone.Hand ? $"return target {GraveyardNoun(e, targetSpec)} from your graveyard to your hand" : null,
            CardEffect.MoveZoneTo when e.Word == ZoneReturnWords.LeftHost => "exile equipped creature", // E9b row 11
            CardEffect.MoveZoneTo when e.Word == ZoneReturnWords.DiedCard && e.Destination == Zone.Battlefield && ParseSelector(e.GroupSelector!).Subtypes is { } sts // E9b row 10
                => $"return that card to the battlefield under your control if it's {Article(string.Join(" or ", sts))} {string.Join(" or ", sts)} card",
            CardEffect.MoveZoneTo when e.Word == ZoneReturnWords.DiedCard => "return it to its owner's hand", // E8a row 4
            CardEffect.MoveZoneTo when e.Word == ZoneReturnWords.SelfFromGraveyard => $"return {name} from your graveyard to your hand",
            CardEffect.MoveZoneTo when e.Word == ZoneReturnWords.ExileUntil => $"exile {(targetSpec != null ? TargetPhrase(targetSpec) : "target permanent")} until {name} leaves the battlefield", // 610.3
            CardEffect.MoveZoneTo when e.Word == DslVocabulary.TargetCreatureYouDontControl && e.Destination == Zone.Exile => "exile target creature you don't control", // D101
            CardEffect.MoveZoneTo when e.Word == "group" && e.Destination == Zone.Exile && e.GroupSelector != null => $"exile {EachNoun(ParseSelector(e.GroupSelector)).Replace("your opponents control", "you don't control", StringComparison.Ordinal)}",
            CardEffect.MoveZoneTo when e.Word == "targetCreatureYouControl" && e.Destination == Zone.Exile => "exile target creature you control",
            CardEffect.MoveZoneTo when e.Word == ZoneReturnWords.MovedByPreviousEffect && e.Destination == Zone.Battlefield => e.DelayUntil == TurnStep.End
                ? $"return {(e.Under == "owner" ? "those cards" : "that card")} to the battlefield under {(e.Under == "owner" ? "their owner's" : "your")} control at the beginning of the next end step"
                : $"return that card to the battlefield under {(e.Under == "owner" ? "its owner's" : "your")} control",
            CardEffect.MoveZoneTo when here != null => e.Destination switch { Zone.Exile => "exile " + here, Zone.Hand => $"return {here} to its owner's hand", _ => null }, // D127
            CardEffect.UntapTarget => e.Word == "triggerObject" ? "untap it" : here != null ? "untap " + here : null,
            CardEffect.MoveZoneTo => e.Destination switch // 0.3.46 (v0.30): in an effect list
            {
                Zone.Exile => "exile target creature",
                Zone.Hand => "return target creature to its owner's hand",
                _ => "put target creature into its owner's graveyard",
            },
            CardEffect.EffectList when e.List is { } el => ListText(el, name, db, targetSpec, eventKind), // 0.3.46 (v0.30, D81)
            CardEffect.Discard => e.Value == 1 ? "discard a card" : $"discard {NumberWord(e.Value)} cards", // 0.3.48 (701.9)
            CardEffect.LookTop => $"look at the top {(e.Value == 1 ? "card" : e.Value + " cards")} of your library; you may reveal {(Noun(EffectHooks.ParseSelectorCached(e.GroupSelector!), false, false) is var ln ? Article(ln) + " " + ln : "")} from among them and put it into your hand"
                + (e.Word == "bottomRandom" ? "; put the rest on the bottom in a random order" : e.Word == "topOrGraveyard" ? "; if you don't, you may put the card into your graveyard" : ""), // E8b (701.20e)
            CardEffect.CastFree => CastFreeText(e), // D100 (608.2g)
            CardEffect.ExileTop => $"exile the top {(e.Amount != null ? "X cards" : e.Value == 1 ? "card" : NumberWord(e.Value) + " cards")} of your library" + (e.Word == "" ? "" // D99
                : $". {Cap(PlayFromExile.Words(e.Word))}, you may play {(e.Amount == null && e.Value == 1 ? "that card" : "those cards")}"),
            CardEffect.DelayedDamage => $"at the beginning of your next end step, {name} deals {e.Value} damage to each opponent for each of those cards that are still exiled", // D99
            CardEffect.PayMana => $"pay {e.Word}", // E8b (118.12)
            CardEffect.CopyPermanent when e.Copy != null => CopyTokens.Text(e, name, KeywordPhrase), // D104 (707.2)
            CardEffect.Proliferate => "proliferate", // E9b (701.34a)
            CardEffect.DestroyGroup => $"destroy all {Noun(EffectHooks.ParseSelectorCached(e.GroupSelector!), true)}", // E9b (701.8)
            CardEffect.PutBackOnTop => $"put {(e.Value == 1 ? "a card" : NumberWord(e.Value) + " cards")} from your hand on top of your library{(e.Value == 1 ? "" : " in any order")}", // E8b (401.4)
            CardEffect.WhenPaid when e.Word == GameEngine.DefendingPlayerWord => $"when you do, exile target creature defending player controls with power less than {name}'s power until {name} leaves the battlefield", // E9b (603.12)
            CardEffect.WhenPaid when e.Word == AttachCreated.Word => $"when you do, attach it to {TargetPhrase(e.ReflexiveTargetSpec!)}", // D105 (603.12)
            CardEffect.AttachSourceTo when e.Word == "triggerObject" && targetSpec != null => $"attach it to {TargetPhrase(targetSpec)}", // D105: that ability in an ordering question
            CardEffect.Goad => Goad.Text, // D105 (701.15)
            CardEffect.GainLevel => $"this Class becomes level {e.Value}", // D109
            CardEffect.GrantAbility => $"that creature gains bushido {e.Power}", // D106
            CardEffect.ChangeTypes => $"that creature becomes {Article(e.AddSubtypes!.Value[0])} {string.Join(" ", e.AddSubtypes.Value)} in addition to its other creature types",
            CardEffect.NoCombatDamage => $"{name} assigns no combat damage this turn", // D105 (510.1a)
            CardEffect.WhenPaid => $"when you do, attach {name} to it", // E8b (603.12)
            CardEffect.ChooseWord => e.Word == "color" ? "choose a color" : "choose a creature type", // E8b (608.2d)
            CardEffect.Scry => $"scry {(e.Amount != null ? "X" : e.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))}", // 0.3.50 (701.22a)
            CardEffect.AdditionalLand => e.Value == 1 ? "you may play an additional land this turn" : $"you may play {NumberWord(e.Value)} additional lands this turn", // E8a (305.2)
            CardEffect.CreateToken when e.TokenId != null => (e.Word == "targetController" ? "its controller creates " : "create ") // 0.3.48: in a list
                + TappedToken(TokenPhrase(e.TokenId, e.Amount != null ? int.MinValue : e.Value, db), e.Tapped),
            CardEffect.LoseLife when e.Word == "target" => $"target {e.TargetType} loses {LifeAmount(e)} life", // D132
            CardEffect.LoseLife => PlayerWord(e.Word != "" ? e.Word : e.TargetPlayer) switch
            {
                null => null,
                var (who, one) => $"{who} {(one ? "loses" : "lose")} {LifeAmount(e)} life",
            },
            CardEffect.DamageAny => DamageClause(e, name, amount, targetSpec, eventKind),
            CardEffect.DestroyTargetCreature => e.Word switch
            {
                "targetCreature" => "destroy " + TargetCreature(e.TargetQuality),
                "targetPermanent" => "destroy target permanent", // 0.3.48 (v0.32): in a spell list (part 1's words, 701.8a)
                "targetArtifact" => "destroy target artifact",
                "targetEnchantment" => "destroy target enchantment",
                "triggerObject" => "destroy that creature",
                _ when here != null => "destroy " + here, // D127
                "chosenTarget" when targetSpec != null => "destroy " + TargetPhrase(targetSpec), // D103: a trigger's (Duergar Hedge-Mage)
                "random" when e.GroupSelector != null => $"destroy one {Noun(ParseSelector(e.GroupSelector), false)} chosen at random",
                _ => null,
            },
            CardEffect.CounterTargetSpell => "counter target spell",
            CardEffect.Pump => SubjectOf(e.Word, e.GroupSelector, name, targetSpec, e.TargetQuality) is var (sw, one) && sw != null
                ? $"{sw} {(one ? "gets" : "get")} {PumpPT(e)}{DurationTail(e.Duration)}" : null,
            CardEffect.GrantKeyword when e.Word == "group" && (e.Keywords ?? ImmutableArray.Create(e.Keyword ?? "")) is var said && said.Any(GroupRules.Words.Contains) => // D133: a rule, not a word they have
                Noun(ParseSelector(e.GroupSelector!), true) + " " + AndList((said.All(GroupRules.Words.Contains) ? Array.Empty<string>() : new[] { "gain " + AndList(said.Where(k => !GroupRules.Words.Contains(k)).Select(KeywordPhrase).ToList()) + DurationTail(e.Duration) })
                    .Concat(said.Where(GroupRules.Words.Contains).Select(k => "can't " + (k == Keywords.CantBlock ? "block" : k == Keywords.CantAttack ? "attack" : "be blocked") + " this turn")).ToList()),
            CardEffect.GrantKeyword => SubjectOf(e.Word, e.GroupSelector, name, targetSpec, e.TargetQuality) is var (gw, gone) && gw != null
                ? $"{gw} {(gone ? "gains" : "gain")} {AndList((e.Keywords ?? ImmutableArray.Create(e.Keyword ?? "")).Select(KeywordPhrase).ToList())}{DurationTail(e.Duration)}" : null,
            CardEffect.RemoveKeyword => SubjectOf(e.Word, e.GroupSelector, name, targetSpec) is var (rw, rone) && rw != null
                ? $"{rw} {(rone ? "loses" : "lose")} {AndList((e.Keywords ?? ImmutableArray.Create(e.Keyword ?? "")).Select(KeywordPhrase).ToList())}{DurationTail(e.Duration)}" : null, // batch 7b
            CardEffect.GainControl => e.Word == "targetCreature" ? "gain control of target creature" + DurationTail(e.Duration) : null,
            CardEffect.TapTarget when e.Word == GameEngine.PerOpponentWord => "for each opponent, tap up to one target creature that player controls", // E9b
            CardEffect.TapTarget when e.Word == "group" => $"tap all {Noun(ParseSelector(e.GroupSelector!), true)}", // D133
            CardEffect.TapTarget => e.Word == "targetCreature" ? "tap " + TargetCreature(e.TargetQuality)
                : here != null ? "tap " + here : null, // 0.3.53, D127
            CardEffect.Attach when e.Word == "target" && here != null => $"attach {name} to {here}", // D132
            CardEffect.Attach => e.Word == "targetCreatureYouControl"
                ? $"attach {name} to target {(e.TargetQuality is { } tq ? QualityTarget(ParseSelector(tq)) : "creature")} you control" : null,
            CardEffect.Search when e.Search is { Library: DslVocabulary.ExiledControllers } => "for each creature exiled this way, its controller searches their library for a basic land card. Those players put those cards onto the battlefield tapped, then shuffle", // D101
            CardEffect.Search when e.Search is { Library: "targetController" } => "its controller searches their library" + SearchCardClause(e.Search)["search your library".Length..], // 0.3.53
            CardEffect.Search when e.Search != null => SearchCardClause(e.Search),
            CardEffect.PreventDamageShield => $"prevent the next {(e.Value == 1 ? "1" : NumberWord(e.Value))} damage that would be dealt to {name} this turn", // 0.3.42 (615.7)
            CardEffect.RedirectNextDamage => $"the next time a source of your choice would deal damage this turn, that damage is dealt to {name} instead", // 0.3.42 (609.7a)
            CardEffect.RollDice when e.Results is { } rows => RowsText(rows, name, db, targetSpec, eventKind) is { } rt
                ? $"{(e.RollPlus != null && rows.Any(r => r.Effects.Any(x => StackCopies.IsWord(x.Word))) ? "choose target spell or ability with one or more targets. Roll" : "roll")} a d{e.Sides}{(e.RollPlus is { } plus ? " and add " + $"the greatest {plus.Stat ?? "power"} among {Noun(plus.Of!, true)}" : "")}. " + rt : null, // 0.3.51 (v0.35, 706.3a)
            CardEffect.RollDice => e.Value == 1 ? $"roll a d{e.Sides}" : $"roll {NumberWord(e.Value)} d{e.Sides}",
            CardEffect.UntapGroup when e.GroupSelector != null => $"untap {EachNoun(ParseSelector(e.GroupSelector))}", // 0.3.51 (v0.35)
            CardEffect.AddCounters => CounterTarget(e, name, targetSpec) is { } ct
                ? $"put {CounterCount(e, amount)} on {ct}" : null,
            _ => null,
        };
        if (c == null) return null;
        return tail != null ? c + ". " + tail[..^1] : c; // "… X damage to each opponent. X is the number of …"
    }

    /// <summary>0.3.53 (v0.36, D87): a "target creature" with more said about it: "attacking creature" (combatTarget), "other
    /// creature you control" (qualifiedTarget).</summary>
    /// <summary>D103: "artifact card", the card a zone return targets (its filter rides on the effect or as the trigger's target).</summary>
    private static string GraveyardNoun(AbilityEffect e, string? targetSpec)
        => (e.TargetQuality ?? targetSpec) is { } q ? Noun(ParseSelector(q) with { Controller = null }, false) : "card";

    /// <summary>106.6a, 603.7a (D97, D103): "When that mana is spent to cast [spell], [effects]", the rider of <paramref name="mana"/>; null when it has none.</summary>
    internal static string? RiderText(AbilityEffect mana, string name, CardDatabase? db)
        => mana is { RiderSpentOn: { } on, RiderEffect.List: { } does }
            ? $"When that mana is spent to cast {ANoun(ParseSelector(on), false)}, {string.Join(", then ", does.Select(x => EffectClause(x, name, db, null, null)))}." : null;

    private static string TargetCreature(string? quality)
    {
        if (quality == null) return "target creature";
        var q = ParseSelector(quality);
        if (L(q.State).Any() || !q.AnyOf.IsDefaultOrEmpty) return "target " + CombatWords(quality) + " creature";
        var full = System.Text.Json.Nodes.JsonNode.Parse(quality)!.AsObject();
        full["of"] = "permanent"; full["types"] = new System.Text.Json.Nodes.JsonArray("Creature");
        return TargetPhrase(full.ToJsonString());
    }

    /// <summary>0.3.42 (§7): "attacking", "attacking or blocking" (a combat target's state, manifest combatTarget).</summary>
    private static string CombatWords(string quality)
    {
        var q = ParseSelector(quality);
        return !q.AnyOf.IsDefaultOrEmpty ? string.Join(" or ", q.AnyOf.SelectMany(m => L(m.State)))
             : string.Join(" and ", L(q.State));
    }

    private static string? QualityTargetOrNull(string? q) => q == null ? null : QualityTarget(ParseSelector(q));
    /// <summary>"legendary creature", "commander", "Human creature" (the equip quality as the target's noun).</summary>
    private static string QualityTarget(Selector q)
    {
        if (q.Commander == true) return "commander";
        var w = L(q.Supertypes).Select(x => x.ToLowerInvariant()).Concat(L(q.Subtypes)).ToList();
        w.Add("creature");
        return string.Join(" ", w);
    }

    private static string CounterCount(AbilityEffect e, string amount)
    {
        string kind = e.CounterKind is null or "p1p1" ? "+1/+1" : e.CounterKind;
        return e.Amount == null && e.Value == 1 ? $"a {kind} counter" : $"{amount} {kind} counters";
    }

    private static string? CounterTarget(AbilityEffect e, string name, string? targetSpec) => e.Word switch
    {
        "targetCreature" => TargetCreature(e.TargetQuality),
        "targetCreatureYouControl" => "target creature you control", // E8b
        "target" when targetSpec != null => TargetPhrase(targetSpec), // 0.3.53 (v0.36, D87): the trigger's one chosen target
        "self" => name,
        "host" => "equipped creature",
        "triggerObject" => "that creature",
        "group" when e.GroupSelector != null => EachNoun(ParseSelector(e.GroupSelector)),
        "chosenTarget" when targetSpec != null => TargetPhrase(targetSpec),
        _ => null,
    };

    /// <summary>The subject of a pump or keyword grant, and whether it is one object.</summary>
    private static (string? Word, bool One) SubjectOf(string word, string? group, string name, string? targetSpec, string? quality = null) => word switch
    {
        "self" => (name, true),
        "targetCreature" => (TargetCreature(quality), true),
        "targetPermanent" => ("target permanent", true), // 0.3.51 (v0.35): a spell list's target words
        "targetArtifactOrCreature" => ("target artifact or creature", true),
        DslVocabulary.TargetArtifactOrEnchantment => ("target artifact or enchantment", true),
        DslVocabulary.TargetCreatureYouDontControl => ("target creature you don't control", true),
        DslVocabulary.TargetArtifactEnchantmentOrTappedCreature => ("target artifact, enchantment, or tapped creature", true), // D108
        "targetArtifactOrCreatureYouControl" => ("target artifact or creature you control", true),
        "targetCreatureYouControl" => ("target creature you control", true),
        "creaturesYouControl" => ("creatures you control", false),
        "triggerObject" => ("that creature", true),
        "host" => ("equipped creature", true),
        "chosenTarget" or "target" when targetSpec != null => (TargetPhrase(targetSpec), true),
        "group" when group != null => (Noun(ParseSelector(group), true), false),
        _ => (null, true),
    };

    private static string? DamageClause(AbilityEffect e, string name, string amount, string? targetSpec, string? eventKind)
    {
        string subject = e.DamageSource == "triggerObject" ? "that creature" : name;
        string much = e.AmountFromEvent ? "that much damage" : amount + " damage";
        string? to = (e.Word != "" ? e.Word : e.TargetPlayer) switch
        {
            "targetAny" => "any target",
            "target" when e.TargetType is "any" => "any target", // D133: in a list
            "target" when e.TargetType is "player" or "opponent" => "target " + e.TargetType,
            "targetCreature" => TargetCreature(e.TargetQuality), // 0.3.42 (§7)
            "targetCreatureYouControl" => "target creature you control", // 0.3.51 (v0.35)
            "targetPlayer" => "target player",
            "targetOpponent" => "target opponent",
            "you" => "you",
            "eachOpponent" => "each opponent",
            "eachPlayer" => "each player",
            "self" => "itself",
            "triggerPlayer" => eventKind == "object" ? "that creature's controller" : "that player",
            "chosenTarget" or "target" when targetSpec != null => TargetPhrase(targetSpec),
            "group" when e.GroupSelector != null => EachNoun(ParseSelector(e.GroupSelector)),
            _ => null,
        };
        return to == null ? null : $"{subject} deals {much} to {to}";
    }

    private static (string Who, bool One)? PlayerWord(string? w) => w switch
    {
        "you" => ("you", false),
        "targetPlayer" => ("target player", true),
        "targetOpponent" => ("target opponent", true),
        "eachOpponent" => ("each opponent", true),
        "eachPlayer" => ("each player", true),
        _ => null,
    };

    private static string LifeAmount(AbilityEffect e) => e.Amount != null ? "X" : e.Value == 1 ? "1" : NumberWord(e.Value);
    private static string PumpPT(AbilityEffect e)
        => (e.PowerAmount != null ? "+X" : Signed(e.Power, e.Toughness)) + "/" + (e.ToughnessAmount != null ? "+X" : Signed(e.Toughness, e.Power));
    private static string DurationTail(string? d) => d switch { null or "untilEndOfTurn" => " until end of turn", _ => "" };

    // ================================================================== library search (walkthrough §6)

    /// <summary>The card-text form: "search your library for a basic Plains card, reveal it, put it into your hand, then shuffle".</summary>
    public static string SearchCardClause(SearchSpec s)
    {
        bool many = s.Max != 1;
        string it = many ? "them" : "it";
        string qty = s.Max < 0 ? "any number of " + Noun(s.Filter, true, false)
            : s.Max == 1 ? ANoun(s.Filter, false, false)
            : $"up to {NumberWord(s.Max)} " + Noun(s.Filter, true, false);
        var parts = new List<string> { "search your library for " + qty };
        if (s.Reveal) parts.Add("reveal " + it);
        if (s.Shuffle == "beforePlacing") parts.Add("then shuffle and " + PutPhrase(s.Then, it, many, "any order"));
        else
        {
            parts.Add(PutPhrase(s.Then, it, many, "any order"));
            if (s.Shuffle == "after") parts.Add("then shuffle");
        }
        return string.Join(", ", parts);
    }

    /// <summary>0.3.39 (ruling 72e517c §4): the sentence a SearchLibraryRequest shows: what may be found, and what happens to it.</summary>
    public static string SearchRequestSentence(SearchSpec s)
    {
        bool many = s.Max != 1;
        string it = many ? "them" : "it";
        string first;
        if (s.Min > 0)
            first = s.Min == 1 ? $"Find {ANoun(s.Filter, false, false)}. You must find one if your library has any."
                : $"Find {NumberWord(s.Min)} {Noun(s.Filter, true, false)}. You must find that many if your library has them.";
        else first = "Find " + (s.Max < 0 ? "any number of " + Noun(s.Filter, true, false)
            : s.Max == 1 ? "up to one " + Noun(s.Filter, false, false)
            : $"up to {NumberWord(s.Max)} " + Noun(s.Filter, true, false)) + ".";
        string put = PutPhrase(s.Then, it, many, "the order you choose");
        string second;
        if (s.Shuffle == "beforePlacing") second = (s.Reveal ? $"Reveal {it}, then shuffle and " : "Shuffle, then ") + put + ".";
        else
        {
            bool split = s.Then.Length > 1;
            second = (s.Reveal ? $"Reveal {it}" + (split ? ", " : " and ") + put : Cap(put)) + (s.Shuffle == "after" ? ", then shuffle" : "") + ".";
        }
        string third = s.Then.Length > 1 && s.Then[0].Count == 1 ? $" If you find only one, it goes {Dest(s.Then[0].To)}." : "";
        return first + " " + second + third;
    }

    private static string PutPhrase(ImmutableArray<SearchSlot> then, string it, bool many, string order)
    {
        if (then.Length == 0) return "put " + it + " nowhere";
        if (then.Length == 1)
            return then[0].To == "exile" ? "exile " + it
                : "put " + it + " " + Dest(then[0].To) + (then[0].To == "libraryTop" && many ? " in " + order : "");
        if (then.Length == 2 && then[0].Count == 1 && then[1].Count == 1)
            return $"put one {Dest(then[0].To)} and the other {Dest(then[1].To)}";
        return "put " + string.Join(", then ", then.Select(t => (t.Count < 0 ? "the rest" : NumberWord(t.Count)) + " " + Dest(t.To)));
    }

    private static string Dest(string to) => to switch
    {
        "hand" => "into your hand",
        "battlefield" => "onto the battlefield",
        "battlefieldTapped" => "onto the battlefield tapped",
        "graveyard" => "into your graveyard",
        "exile" => "into exile",
        "libraryTop" => "on top of your library",
        _ => "somewhere",
    };

    // ================================================================== cost modifiers (walkthrough §4.2)

    private static string CostModifierSentence(CardDefinition def, CostModifierDef m)
    {
        string amount = m.TotalManaValue != null ? "{X}" : m.Amount.ToString();
        string dir = m.Increases ? "more" : "less";
        string per = m.Per != null ? " for each " + CountedNoun(m.Per) : "";
        string x = m.TotalManaValue != null ? $", where X is the total mana value of {Noun(m.TotalManaValue, true)}" : "";
        string turn = m.Turn switch { "casterTurn" => " during their turn", "notCasterTurn" => " during other players' turns", _ => "" };
        if (m.AppliesTo == "activated")
        {
            var a = m.Affected;
            string subject = m.Keyword == "equip" ? "Equip abilities" : "Activated abilities";
            bool plain = a == null || (L(a.Types).IsEmpty && L(a.Subtypes).IsEmpty && L(a.Supertypes).IsEmpty && L(a.AnyTypes).IsEmpty && L(a.AnySubtypes).IsEmpty);
            string who = plain ? (a?.Controller == "opponent" ? " your opponents activate" : a?.Controller == "you" ? " you activate" : "")
                : " of " + Noun(a!, true);
            string tg = m.Targets is { } t ? " that target " + (t.Self ? def.Name : ANoun(t, false)) : "";
            return $"{subject}{who}{tg} cost {amount} {dir} to activate{per}{turn}{x}.";
        }
        var af = m.Affected ?? new Selector("spell", null, false, null, null, false, ImmutableArray<string>.Empty, ImmutableArray<string>.Empty,
            ImmutableArray<string>.Empty, ImmutableArray<string>.Empty, ImmutableArray<string>.Empty, ImmutableArray<string>.Empty);
        string cast = af.Controller switch { "you" => " you cast", "opponent" => " your opponents cast", _ => "" };
        if (!L(af.AnyColors).IsEmpty)
        {
            string colors = OrList(L(af.AnyColors).Select(ColorWord).ToList());
            return $"Each {Noun(af with { AnyColors = ImmutableArray<string>.Empty, Controller = null }, false, false)}{cast} that's {colors} costs {amount} {dir} to cast{per}{turn}{x}.";
        }
        return Cap($"{Noun(af with { Controller = null }, true, false)}{cast} cost {amount} {dir} to cast{per}{turn}{x}.");
    }

    /// <summary>0.3.42 (D77): a rule static's line (Ghostly Prison's Oracle wording for attackCost).</summary>
    /// <summary>D110: "artifact spells and colorless spells": each alternative of an `anyOf` with its own noun.</summary>
    private static string SpellsNoun(Selector s) => OneStatOf(s) is { } one ? one : string.Join(" and ", s.AnyOf.IsDefaultOrEmpty ? new[] { Noun(s, true, false).Replace(" or ", " and ", StringComparison.Ordinal) }
        : s.AnyOf.Select(m => Noun(m with { Of = "spell" }, true, false)));
    /// <summary>D113: "creature spells with power or toughness 1 or less": two alternatives that differ in the characteristic alone.</summary>
    private static string? OneStatOf(Selector s)
        => s.AnyOf is { IsDefault: false, Length: 2 } a && a[0].Stats is { IsDefault: false, Length: 1 } p && a[1].Stats is { IsDefault: false, Length: 1 } t && p[0] with { Stat = t[0].Stat } == t[0]
           && Noun(a[0] with { Of = "spell", Stats = default }, true, false) is var n && n == Noun(a[1] with { Of = "spell", Stats = default }, true, false)
            ? $"{n} with {p[0].Stat} or {StatsPhrase(a[1].Stats)}" : null;
    private static string RuleStaticSentence(RuleStaticDef rs, string name = "this permanent")
    {
        bool walkers = rs.Player == Planeswalkers.Covers; // D107 (Norn's Annex, Sphere of Safety)
        string who = walkers ? "you or planeswalkers you control" : "you";
        return rs.Node switch
        {
            "attackCost" or "extraTrigger" when rs.While != null => char.ToUpperInvariant(WhilePhrase(rs.While)[0]) + WhilePhrase(rs.While)[1..] + ", " + char.ToLowerInvariant(RuleStaticSentence(rs with { While = null })[0]) + RuleStaticSentence(rs with { While = null })[1..],
            "attackCost" when rs.Per != null => rs.Cost!.ToString() == "{1}" // E10 (Sphere of Safety)
                ? $"Creatures can't attack {who} unless their controller pays {{X}} for each of those creatures, where X is the number of {Noun(ParseSelector(rs.Per), true)}."
                : $"Creatures can't attack {who} unless their controller pays {rs.Cost} for each of those creatures for each {CountedNoun(ParseSelector(rs.Per))}.",
            "attackCost" => $"Creatures can't attack {who} unless their controller pays {rs.Cost} for each {(walkers ? "of those creatures" : "creature they control that's attacking you")}.",
            "castAsThoughFlash" => $"You may cast {Noun(ParseSelector(rs.Spells!), true, false).Replace(" or ", " and ", StringComparison.Ordinal)} as though they had flash.", // E8a row 7
            DslVocabulary.CastForManaValue => $"You may pay {{X}} rather than pay the mana cost for {Noun(ParseSelector(rs.Spells!), true, false)} you cast, where X is that spell's mana value.", // D101
            LibraryTop.See => "You may look at the top card of your library any time.", // D110 (401.5)
            LibraryTop.Cast => $"You may cast {SpellsNoun(ParseSelector(rs.Spells!))} from the top of your library.",
            GraveyardStatic.Node => $"During your turn, you may cast {SpellsNoun(ParseSelector(rs.Spells!))} from your graveyard. If you cast a spell this way, that creature enters with a finality counter on it. (If a creature with a finality counter on it would die, exile it instead.)", // D113
            CantBeCountered.Node => Cap(Noun(ParseSelector(rs.Spells!), true, false)) + " you control can't be countered.", // D106
            "extraTrigger" => $"If a triggered ability of {(ParseSelector(rs.Affected!) is { Self: false } es ? ANoun(es, false) : "this permanent")} triggers, it triggers an additional time.", // E8a row 10
            "freeFirstEquip" when rs.While?.Contains("\"turn\"") == true => "You may pay {0} rather than pay the equip cost of the first equip ability you activate during each of your turns.", // E9a
            "freeFirstEquip" when rs.While != null => char.ToUpperInvariant(WhilePhrase(rs.While)[0]) + WhilePhrase(rs.While)[1..] + ", y" + RuleStaticSentence(rs with { While = null })[1..],
            "freeFirstEquip" => "You may pay {0} rather than pay the equip cost of the first equip ability you activate each turn.",
            "equipAtInstantSpeed" => "During your turn, you may activate equip abilities any time you could cast an instant.",
            LegendRule.Node => $"The \"legend rule\" doesn't apply to {Noun(ParseSelector(rs.Affected!), true).Replace("permanent tokens", "tokens", StringComparison.Ordinal)}.", // D104 (704.5j)
            WholeStatics.AttackLimit => $"No more than {NumberWord(rs.N)} creature{(rs.N == 1 ? "" : "s")} can attack {name} each combat.", // D108 (508.1c)
            AttackDuties.IfAble => $"{name} attacks each combat if able.", // D117 (508.1d)
            WholeStatics.LoyaltyAtInstantSpeed => $"As long as {name} entered this turn, you may activate its loyalty abilities any time you could cast an instant.", // D108 (606.3)
            WholeStatics.ExtraDice => rs.N == 1 ? "If you would roll one or more dice, instead roll that many dice plus one and ignore the lowest roll." // D109 (706.6)
                : $"If you would roll one or more dice, instead roll that many dice plus {NumberWord(rs.N)} and ignore the {NumberWord(rs.N)} lowest rolls.",
            "noMaximumHandSize" => "You have no maximum hand size.", // 0.3.42 (§8)
            "cantCast" => $"Each player can't cast more than {NumberWord(rs.N)} spell{(rs.N == 1 ? "" : "s")} each turn.", // 0.3.42 (§4)
            _ => throw new InvalidOperationException($"no sentence for rule static '{rs.Node}'"),
        };
    }

    /// <summary>"This spell costs {1} less to cast for each attacking creature you control."</summary>
    private static string SelfCostSentence(CostModifierDef m, string what, string verb, string name)
    {
        string amount = m.TotalManaValue != null ? "{X}" : m.Amount.ToString();
        string per = m.Per is { Of: "card" } gy ? " for each " + Noun(gy, false, false) + " in your graveyard" : m.Per != null ? " for each " + CountedNoun(m.Per) : "";
        string x = m.TotalManaValue != null ? $", where X is the total mana value of {Noun(m.TotalManaValue, true)}" : "";
        string turn = m.Turn switch { "casterTurn" => " during your turn", "notCasterTurn" => " during other players' turns", _ => "" };
        string tg = m.Targets is { } t ? $" if it targets {(t.Self ? name : ANoun(t, false))}" : "";
        return $"This {what} costs {amount} {(m.Increases ? "more" : "less")} to {verb}{per}{tg}{turn}{x}{(m.IfMonarch ? " if you're the monarch" : "")}.";
    }

    // ================================================================== header, keywords, statics

    private static string Header(CardDefinition def)
    {
        string cost = def.Cost != null ? " " + def.Cost.ToString() : "";
        return $"{def.Name}{cost} — {def.TypeLine}{(def.Loyalty is int n ? $" (loyalty {n})" : "")}"; // D107
    }

    private static string? GrantAffectedWho(string json)
    {
        using var d = System.Text.Json.JsonDocument.Parse(json);
        // 0.3.45 (v0.29, filteredAffected): "Other Samurai creatures you control".
        if (d.RootElement.TryGetProperty("types", out _) || d.RootElement.TryGetProperty("anyTypes", out _) || d.RootElement.TryGetProperty("other", out _)) { string n = Noun(ParseSelector(json), true); return char.ToUpperInvariant(n[0]) + n[1..]; }
        var subs = d.RootElement.TryGetProperty("subtypes", out var se) ? se.EnumerateArray().Select(x => x.GetString()!).ToList() : new List<string>();
        return subs.Count == 1 ? Plural(subs[0]) + " you control" : null;
    }

    private static string StaticSentence(CardDefinition def, StaticDef s, CardDatabase? db)
    {
        string? who = s.Target switch
        {
            "otherCreaturesYouControl" => "Other creatures you control",
            "creaturesYouControl" => "Creatures you control",
            "eachCreature" => "All creatures",
            "equippedCreature" => "Equipped creature", // AE (301.5a)
            "self" => def.Name, // 0.3.36 (Konda's Hatamoto)
            { } j when j.StartsWith("{", StringComparison.Ordinal) => GrantAffectedWho(j), // 0.3.42 (§8): "Treasures you control"
            _ => null,
        };
        if (who == null) return Marker;
        bool one = s.Target is "equippedCreature" or "self";
        string V(string single, string plural) => one ? single : plural;
        string tail = s.Duration switch
        {
            "untilEndOfTurn" => " until end of turn",
            "whileSourceRemains" => $" for as long as {def.Name} remains on the battlefield",
            "asLongAs" when s.WhileRequiresCommander => " as long as you control your commander",
            "asLongAs" when s.WhileControlsDef != null => $" as long as you control {DefNoun(s.WhileControlsDef, db)}",
            "asLongAs" when ClassLevels.LevelOf(s.WhileCond) != null => "", // D109: it stands under its level bar
            "asLongAs" when s.WhileCond != null => " " + WhilePhrase(s.WhileCond), // 0.3.36
            _ => "",
        };
        string? sentence = s.Node switch
        {
            "grantKeyword" when s.Keyword is Keywords.CantBeBlocked or Keywords.CantAttack or Keywords.CantBlock
                => $"{who} {s.Keyword switch { Keywords.CantBeBlocked => "can't be blocked", Keywords.CantAttack => "can't attack", _ => "can't block" }}{tail}.",
            "grantKeyword" => $"{who} {V("has", "have")} {KeywordPhrase(s.Keyword ?? "")}{tail}.",
            "grantAbility" when s.GrantIndex is int mgi && def.GrantedAbilities is { } mga && mgi < mga.Count && mga[mgi].Trigger is { Effect: CardEffect.AttackingCopies }
                => $"{who} {V("has", "have")} myriad{tail}.", // 0.3.42 (702.116a): a granted keyword reads as the keyword
            "grantAbility" when s.GrantIndex is int egi && def.GrantedAbilities is { } ega && egi < ega.Count && ega[egi].Activated is { Keyword: "equip" } eqa
                => $"{who} {V("has", "have")} equip {eqa.Costs.Mana ?? ManaCost.Zero}{tail}.", // E9a row 3
            "grantAbility" when s.GrantIndex is int gi && def.GrantedAbilities is { } ga && gi < ga.Count =>
                GrantedText(ga[gi], db, s.Target is { } gtj && gtj.StartsWith("{", StringComparison.Ordinal) && gtj.Contains("\"Treasure\"") ? "this artifact" : "this creature") is var gt && gt.Contains(Marker) ? Marker : $"{who} {V("has", "have")} \"{gt}\"" + (tail == "" ? "" : tail + "."), // 0.3.36 (113.10); 0.3.39 the quote ends the sentence
            "modifyPT" when s.Amounts != null && (s.Power != 0 || s.Toughness != 0) => Marker, // batch 7b: a computed side and a fixed one
            "modifyPT" when s.Amounts != null => StaticAmountSentence(who, V("gets", "get"), s.Amounts, tail), // 0.3.45 (v0.29)
            "pump" or "modifyPT" => $"{who} {V("gets", "get")} {Signed(s.Power, s.Toughness)}/{Signed(s.Toughness, s.Power)}{tail}.",
            "definePT" => $"{who} {V("has", "have")} base power and toughness {s.Power}/{s.Toughness}{tail}.",
            "setPT" => $"{who} {V("becomes", "become")} {s.Power}/{s.Toughness}{tail}.",
            "removeKeyword" => $"{who} {V("loses", "lose")} {KeywordPhrase(s.Keyword ?? "")}{tail}.",
            "removeAllAbilities" => $"{who} {V("loses", "lose")} all abilities{tail}.",
            "changeTypes" => $"{who} {ChangeTypesPhrase(s, one)}{tail}.",
            "changeColors" => $"{who} {V("becomes", "become")} {AndList((s.Colors ?? new List<string>()).Select(ColorWord).ToList())}{tail}.",
            "setController" => s.Player switch
            {
                "you" => $"{who} {V("is", "are")} controlled by you{tail}.",
                "opponent" => $"{who} {V("is", "are")} controlled by an opponent{tail}.",
                _ => null,
            },
            _ => null,
        };
        if (sentence == null) return Marker;
        if (s.Zone == "graveyard" && s.Duration == "asLongAs" && s.WhileCond != null && tail.StartsWith(" as long as ", StringComparison.Ordinal))
        {
            string body = sentence[..^(tail.Length + 1)];
            return $"As long as {def.Name} is in your graveyard and {tail[" as long as ".Length..]}, " + char.ToLowerInvariant(body[0]) + body[1..] + ".";
        }
        return s.Zone == "graveyard" ? $"As long as {def.Name} is in your graveyard, " + char.ToLowerInvariant(sentence[0]) + sentence[1..] : sentence; // 0.3.36 (113.6b)
    }

    /// <summary>0.3.36: a static's v0.6 `while` (host, turn, controls a selector) in words.</summary>
    private static string WhilePhrase(string json)
    {
        using var d = JsonDocument.Parse(json);
        var r = d.RootElement;
        string kind = r.GetProperty("condition").GetString()!;
        Selector? sel = r.TryGetProperty("selector", out var se) ? Selectors.Parse(se) : null;
        return kind switch
        {
            "turn" => r.TryGetProperty("whose", out var w) && w.GetString() == "opponent" ? "during an opponent's turn" : "during your turn",
            "enduringStory" => "as long as you have an enduring story", // E8a
            WholeStatics.EnteredThisTurn => "as long as this permanent entered this turn", // D108
            "host" when sel != null => "as long as equipped creature is " + (sel.Commander == true ? "a commander"
                : OnlySupertypes(sel) ? AndList(L(sel.Supertypes).Select(x => x.ToLowerInvariant()).ToList()) : ANoun(sel, false, false)),
            "controls" when sel != null => $"as long as you control {(r.TryGetProperty("atLeast", out var wal) && wal.TryGetInt32(out int wn) && wn > 1 ? $"{NumberWord(wn)} or more {Noun(sel, true, false)}" : ANoun(sel, false, false))}",
            _ => "as long as " + Marker,
        };
    }

    private static bool OnlySupertypes(Selector s) => !L(s.Supertypes).IsEmpty && L(s.Types).IsEmpty && L(s.Subtypes).IsEmpty
        && L(s.AnyTypes).IsEmpty && L(s.AnySubtypes).IsEmpty && L(s.Colors).IsEmpty && L(s.Stats).IsEmpty && L(s.Keywords).IsEmpty;

    /// <summary>0.3.42 (§7): a `step` activateIf reads "Activate only during …" (no "if").</summary>
    private static bool CondIsStep(string json)
    {
        using var d = JsonDocument.Parse(json);
        return d.RootElement.TryGetProperty("condition", out var c) && c.GetString() == "step";
    }

    /// <summary>0.3.39: a v0.6 condition (activateIf, trigger `condition`): controls, opponents, controlsCommander, is.</summary>
    private static string CondPhrase(string json)
    {
        using var d = JsonDocument.Parse(json);
        var r = d.RootElement;
        string kind = r.GetProperty("condition").GetString()!;
        int atLeast = r.TryGetProperty("atLeast", out var al) && al.TryGetInt32(out int n) ? n : 1;
        Selector? sel = r.TryGetProperty("selector", out var se) && se.ValueKind == JsonValueKind.Object ? Selectors.Parse(se) : null;
        return kind switch
        {
            "controls" when sel != null => "you control " + (atLeast <= 1 ? ANoun(sel, false, false) : $"{NumberWord(atLeast)} or more {Noun(sel, true, false)}"),
            "opponents" => "you have " + (atLeast <= 1 ? "an opponent" : NumberWord(atLeast) + " or more opponents"),
            "controlsCommander" => "you control your commander",
            "firstCombatPhase" => "it's the first combat phase of the turn", // 0.3.42 (§5)
            Monarch.NoMonarch => "there is no monarch", // D112
            Prepared.Condition when sel != null => $"there {(atLeast == 1 ? "is a" : "are " + NumberWord(atLeast) + " or more")} {Prepared.Kinds(sel)}card{(atLeast == 1 ? "" : "s")} in your graveyard", // D119
            "step" => "during the end of combat step", // 0.3.42 (§7)
            "is" when sel != null => "it's " + IsPhrase(sel),
            _ => Marker,
        };
    }

    /// <summary>"enchanted or equipped" for an attachedBy-only selector; otherwise "a &lt;noun&gt;".</summary>
    private static string IsPhrase(Selector s)
    {
        bool onlyAttached = s.AttachedBy != null && L(s.Types).IsEmpty && L(s.Subtypes).IsEmpty && L(s.AnyTypes).IsEmpty && L(s.Supertypes).IsEmpty;
        return onlyAttached ? AttachedWord(s.AttachedBy!) : ANoun(s, false, false);
    }

    /// <summary>0.3.36: a keyword in running text: "protection from black", "nonbasic landwalk", "ward {2}".</summary>
    internal static string KeywordPhrase(string kw)
    {
        if (kw.StartsWith("protection:", StringComparison.Ordinal))
        {
            string q = kw["protection:".Length..];
            return q == "outsideCommanderIdentity" ? "protection from each color that's not in your commander's color identity"
                : q == "@chosen:color" ? "protection from the chosen color" : "protection from " + ColorWord(q);
        }
        if (kw.StartsWith("landwalk:", StringComparison.Ordinal))
        {
            try
            {
                using var d = JsonDocument.Parse(kw["landwalk:".Length..]);
                var sel = Selectors.Parse(d.RootElement);
                string pre = L(sel.NotSupertypes).IsEmpty ? "" : string.Join(" ", sel.NotSupertypes.Select(x => "non" + x.ToLowerInvariant())) + " ";
                string sub = L(sel.Subtypes).IsEmpty ? "land" : string.Join(" ", sel.Subtypes).ToLowerInvariant();
                return pre + sub + "walk";
            }
            catch (JsonException) { return "landwalk"; }
        }
        if (kw.StartsWith("ward:", StringComparison.Ordinal)) return "ward " + kw["ward:".Length..];
        return kw switch { Keywords.CantBeBlocked => "\"can't be blocked\"", _ => kw.Replace('_', ' ') };
    }

    private static string Signed(int n) => n >= 0 ? $"+{n}" : $"{n}";
    /// <summary>One side of a change to power and toughness: a zero takes the sign of a minus beside it, as cards print it ("-4/-0").</summary>
    private static string Signed(int n, int beside) => n == 0 && beside < 0 ? "-0" : Signed(n);

    private static string KeywordSentence(CardDefinition def, string kw) => kw switch
    {
        Keywords.CantAttack => $"{def.Name} can't attack.",
        Keywords.CantBlock => $"{def.Name} can't block.",
        Keywords.Ward => def.WardCost != null ? $"Ward {def.WardCost}." : "Ward.",
        Keywords.CantBeBlocked => $"{def.Name} can't be blocked.", // 0.3.36
        _ => Cap(KeywordPhrase(kw)) + ".",
    };

    private static string ChangeTypesPhrase(StaticDef s, bool one)
    {
        var adds = new List<string>();
        adds.AddRange(s.AddTypes ?? Enumerable.Empty<string>());
        adds.AddRange(s.AddSubtypes ?? Enumerable.Empty<string>());
        var rems = new List<string>();
        rems.AddRange(s.RemoveTypes ?? Enumerable.Empty<string>());
        rems.AddRange(s.RemoveSubtypes ?? Enumerable.Empty<string>());
        string add = string.Join(" ", adds);
        string isAre = one ? "is " + Article(add) + " " + add : "are " + string.Join(" ", adds.Take(adds.Count - 1).Concat(adds.Count > 0 ? new[] { Plural(adds[^1]) } : Array.Empty<string>()));
        string lose = one ? "loses" : "lose";
        if (adds.Count > 0 && rems.Count > 0) return $"{isAre} and {lose} {string.Join(" ", rems)}";
        if (adds.Count > 0) return $"{isAre} in addition to {(one ? "its" : "their")} other types";
        return $"{lose} {string.Join(" ", rems)}";
    }

    // ================================================================== replacements

    /// <summary>One deterministic sentence per replacement ability:
    /// "If {trigger}, instead {instead}{duration tail}."</summary>
    private static string ReplacementSentence(CardDefinition def, ReplacementDef r, CardDatabase? db = null)
    {
        if (r.ReplacesEvent == DslVocabulary.EntryEvent) // C1: "This enters tapped unless you control two or more basic lands."
        {
            if (r.ChooseWords is { } words) return $"As {def.Name} enters, choose {ChosenWords.Or(words)}."; // D99 (614.12c)
            if (r.InsteadNode == "choose" && r.ChooseKind is { } ck) return $"As {def.Name} enters, choose a {(ck == "color" ? "color" : "creature type")}."; // D103
            if (r.InsteadNode == Riot.Node) return r.Affected is { } rioters ? $"{Cap(Noun(rioters, true))} have riot. (They enter with your choice of a +1/+1 counter or haste.)" : $"{def.Name} enters with your choice of a +1/+1 counter or haste."; // D106 (702.136a)
            if (r is { InsteadNode: "enterAsCopy", CopyOf: { } copied, Unless: null }) // D117 (707.5)
                return $"{(r.CopyOptional ? $"You may have {def.Name} enter" : $"{def.Name} enters")} as a copy of any {CountedNoun(copied)}{(copied.Controller is "you" or "opponent" ? "" : " on the battlefield")}.";
            string? how = r.InsteadNode switch
            {
                "enterTapped" => "tapped",
                "enterUntapped" => "untapped",
                "enterWithCounters" when r.InsteadCount?.Of is { } per => $"with {Article(r.CounterKind ?? "+1/+1")} {r.CounterKind ?? "+1/+1"} counter on it for each {CountedNoun(per)}", // D103
                "enterWithCounters" when r.CounterKind is { } nk => $"with {(r.InsteadAmount == 1 ? Article(nk) : NumberWord(r.InsteadAmount))} {nk} counter{(r.InsteadAmount == 1 ? "" : "s")} on it",
                "enterWithCounters" => $"with {(r.InsteadAmount == 1 ? "a" : NumberWord(r.InsteadAmount))} +1/+1 counter{(r.InsteadAmount == 1 ? "" : "s")} on it",
                _ => null,
            };
            if (how == null) return Marker;
            string who = r.Affected is not { } theirs ? def.Name + " enters" // D117: "Creatures your opponents control enter tapped."
                : r.InsteadNode == "enterWithCounters" ? Cap(EachNoun(theirs)) + " enters" : Cap(Noun(theirs, true)) + " enter";
            return $"{who} {how}{(r.Unless != null ? " unless " + UnlessPhrase(r.Unless) : "")}.";
        }
        if (r.ReplacesEvent == "damage" && r.InsteadNode == "addDamage") // 0.3.42 (614.1a, Torbran)
            return $"If {DamageSourcePhrase(r.Source)} would deal damage to {(r.InsteadTarget == "eachOpponent" ? "an opponent or a permanent an opponent controls" : DamageShieldPhrase(def, r))}, it deals that much damage plus {r.InsteadAmount} instead.";
        if (r.ReplacesEvent == "damage" && r.InsteadNode == "lifeFloor") // 0.3.42 (614.1a, Worship)
            return $"{(r.WhileCond is { } wc ? $"If you control {EntryNoun(wc)}, d" : "D")}amage that would reduce your life total to less than {r.InsteadAmount} reduces it to {r.InsteadAmount} instead.";
        string? trigger = r.ReplacesEvent switch
        {
            "draw" => (r.Scope == "each" ? "a player" : "you") + " would draw a card",
            "damage" => (r.DamageScope == "combat" ? "combat damage" : "damage") + " would be dealt to " + DamageShieldPhrase(def, r),
            "dies" => r.Scope switch
            {
                "self" => $"{def.Name} would die",
                "you" => "a creature you control would die",
                _ => "a creature would die",
            },
            "zoneChange" => ZoneTriggerPhrase(def, r) + " would move" + ZoneFilterPhrase(r),
            "lifeGain" => (r.Scope == "each" ? "a player" : "you") + " would gain life",
            "lifeLoss" => (r.Scope == "each" ? "a player" : "you") + " would lose life",
            _ => null,
        };
        string? instead = r.InsteadNode switch
        {
            "skip" => "that doesn't happen",
            "moveZone" => MoveInsteadPhrase(r.InsteadDestination) + " instead",
            "preventDamage" => r.PreventAll ? "prevent all of that damage" : $"prevent {r.InsteadAmount} of that damage", // 0.3.31: "all"
            "draw" => $"draw {r.InsteadAmount} card{(r.InsteadAmount == 1 ? "" : "s")} instead",
            "gainLife" => r.InsteadDoubles ? "gain twice that much life instead" : $"gain {r.InsteadAmount} life instead",
            "createToken" => "create " + TokenPhrase(r.InsteadTokenId, r.InsteadAmount, db) + " instead",
            _ => null,
        };
        if (trigger == null || instead == null) return Marker;
        string tail = r.Duration switch
        {
            "untilEndOfTurn" => " until end of turn",
            "whileSourceRemains" => $" for as long as {def.Name} remains on the battlefield",
            "asLongAs" when r.WhileRequiresCommander => " as long as you control your commander",
            "asLongAs" when r.WhileControlsDef != null => $" as long as you control {DefNoun(r.WhileControlsDef, db)}",
            _ => "",
        };
        if (r.WhileTurn != null) return $"During {(r.WhileTurn == "you" ? "your turn" : "each opponent's turn")}, if {trigger}, {instead}."; // 0.3.31: the turn gate
        return $"If {trigger}, {instead}{tail}.";
    }

    private static string UnlessPhrase(EntryCondition c) => c.Kind switch
    {
        "any" when c.Of!.All(x => x.Kind == "controls" && x.AtLeast == 1 && x.Selector != null)
            => "you control " + OrList(c.Of!.Select(x => ANoun(x.Selector!, false, false)).ToList()),
        "any" => string.Join(" or ", c.Of!.Select(UnlessPhrase)),
        "not" => "it is not the case that " + UnlessPhrase(c.Of![0]),
        "opponents" => "you have " + (c.AtLeast == 1 ? "an opponent" : NumberWord(c.AtLeast) + " or more opponents"), // 0.3.38 (800.4a)
        _ => "you control " + (c.AtLeast == 1 ? ANoun(c.Selector!, false, false) : NumberWord(c.AtLeast) + " or more " + Noun(c.Selector!, true, false)),
    };

    /// <summary>0.3.42: "a red source you control" from a replacement's source selector (v0.28).</summary>
    private static string DamageSourcePhrase(Selector? s)
    {
        if (s == null) return "a source";
        var cs = !s.Colors.IsDefaultOrEmpty ? s.Colors : !s.AnyColors.IsDefaultOrEmpty ? s.AnyColors : ImmutableArray<string>.Empty;
        string col = cs.IsEmpty ? "" : string.Join(" or ", cs.Select(ColorWord)) + " ";
        string own = s.Controller switch { "you" => " you control", "opponent" => " an opponent controls", _ => "" };
        return (col.Length > 0 && "aeiou".Contains(col[0]) ? "an " : "a ") + col + "source" + own;
    }

    private static string EntryNoun(EntryCondition wc) => wc.Selector is { Types.IsDefaultOrEmpty: false } ws ? "a " + ws.Types[0].ToLowerInvariant() : "a permanent";

    private static string DamageShieldPhrase(CardDefinition def, ReplacementDef r)
        => r.InsteadTarget switch
        {
            "you" => "you",
            "self" => def.Name,
            "eachCreature" => r.Scope == "you" ? "a creature you control" : "a creature",
            "eachOpponent" => "an opponent",
            "eachPlayer" => "a player",
            // Emitting edges (damage→draw/gainLife/token) carry no InsteadTarget
            // (fixed count, no chosen target): phrase the coverage from the
            // replaces scope instead of the prevent-oriented "a permanent".
            null => r.Scope switch
            {
                "you" => "you",
                "self" => def.Name,
                _ => "a permanent or player",
            },
            _ => "a permanent",
        };

    private static string ZoneTriggerPhrase(CardDefinition def, ReplacementDef r)
        => r.Scope switch
        {
            "self" => def.Name,
            "you" => "a card you control",
            _ => "a card",
        };

    private static string ZoneFilterPhrase(ReplacementDef r)
    {
        string f = r.FromZone != null ? $" from {r.FromZone}" : "";
        string t = r.ToZone != null ? $" to {r.ToZone}" : "";
        return f + t;
    }

    private static string MoveInsteadPhrase(string? dest) => dest switch
    {
        "exile" => "exile it",
        "graveyard" => "put it into a graveyard",
        "hand" => "return it to its owner's hand",
        "battlefield" => "put it onto the battlefield",
        "librarytop" => "put it on top of its owner's library",
        "librarybottom" => "put it on the bottom of its owner's library",
        _ => "move it",
    };

    // ================================================================== triggers

    /// <summary>0.3.26: the third-person verb of an object event (dies only for creatures: a noncreature permanent "is put into a
    /// graveyard from the battlefield", the engine's Dies event, 700.4).</summary>
    private static string VerbOf(TriggerEvent e, bool creature, bool plural = false) => (e, plural) switch
    {
        (TriggerEvent.Dies, false) => creature ? "dies" : "is put into a graveyard from the battlefield",
        (TriggerEvent.Dies, true) => creature ? "die" : "are put into a graveyard from the battlefield",
        (TriggerEvent.LeavesBattlefield, false) => "leaves the battlefield", (TriggerEvent.LeavesBattlefield, true) => "leave the battlefield",
        (TriggerEvent.Attacks, false) => "attacks", (TriggerEvent.Attacks, true) => "attack",
        (TriggerEvent.DealsDamage, false) => "deals damage", (TriggerEvent.DealsDamage, true) => "deal damage",
        (TriggerEvent.Blocks, false) => "blocks", (TriggerEvent.Blocks, true) => "block",
        (TriggerEvent.BecomesBlocked, false) => "becomes blocked", (TriggerEvent.BecomesBlocked, true) => "become blocked",
        (TriggerEvent.AttacksUnblocked, false) => "attacks and isn't blocked", (TriggerEvent.AttacksUnblocked, true) => "attack and aren't blocked", // D105
        (TriggerEvent.IsDealtDamage, false) => "is dealt damage", (TriggerEvent.IsDealtDamage, true) => "are dealt damage",
        (TriggerEvent.BecomesTapped, false) => "becomes tapped", (TriggerEvent.BecomesTapped, true) => "become tapped",
        (TriggerEvent.BecomesTarget, false) => "becomes the target of a spell or ability", (TriggerEvent.BecomesTarget, true) => "become the target of a spell or ability",
        (TriggerEvent.EntersBattlefield, false) => "enters the battlefield", (TriggerEvent.EntersBattlefield, true) => "enter the battlefield",
        _ => Marker,
    };

    private static bool CreatureNoun(Selector s) => s.Relation == "host"
        || (L(s.Types).Contains("Creature") && L(s.AnyTypes).IsEmpty) || (L(s.Types).IsEmpty && L(s.AnyTypes).IsEmpty && !L(s.Subtypes).IsEmpty && s.Of == "permanent");

    /// <summary>The event part of an object trigger: "deals combat damage to a player", "becomes the target of a spell or ability
    /// an opponent controls", "enters the battlefield untapped", "attacks alone".</summary>
    private static string EventVerbs(TriggerDef t, bool creature, bool plural)
    {
        string V(TriggerEvent e)
        {
            string v = VerbOf(e, creature, plural);
            if (e == TriggerEvent.EntersBattlefield && t.AllEvents().Skip(1).Any()) v = plural ? "enter" : "enters"; // "enters or attacks" (current Oracle wording)
            if (e == TriggerEvent.DealsDamage && t.Combat) v = plural ? "deal combat damage" : "deals combat damage";
            if (e == TriggerEvent.DealsDamage && t.AmountAtLeast > 0) v = $"{(plural ? "deal" : "deals")} {t.AmountAtLeast} or more {(t.Combat ? "combat " : "")}damage"; // 0.3.42
            if (e == TriggerEvent.DealsDamage && t.Recipient is { } rc) v += " to " + RecipientPhrase(rc);
            if (e == TriggerEvent.BecomesTarget && t.By is { Of: "spell" }) v = v.Replace(" a spell or ability", " a spell"); // 0.3.42 (§8)
            if (e == TriggerEvent.BecomesTarget && t.By is { } by)
                v += by.Controller switch { "opponent" => " an opponent controls", "you" => " you control", _ => "" };
            if (e == TriggerEvent.EntersBattlefield && t.EnterState != null) v += " " + t.EnterState;
            if (e == TriggerEvent.Attacks && t.Alone) v += " alone";
            if (t.Partner is { } pt) // 0.3.36 (INT-23): the other creature of the block
                v += (e == TriggerEvent.Blocks ? " " : " by ") + ANoun(pt with { Types = ImmutableArray.Create("Creature") }, false);
            return v;
        }
        return string.Join(" or ", t.AllEvents().Select(V));
    }

    private static string RecipientPhrase(Selector r) => r.Of switch
    {
        "player" => r.Controller switch { "opponent" => "an opponent", "you" => "you", _ => "a player" },
        _ => ANoun(r, false),
    };

    private static string TriggerWhen(CardDefinition def, TriggerDef t, CardDatabase? db)
    {
        string scoped(string yours, string each) => t.Scope == "each" ? each : yours;
        string when = t.Event switch
        {
            TriggerEvent.Upkeep => scoped("At the beginning of your upkeep", "At the beginning of each upkeep"),
            TriggerEvent.EndStep => scoped("At the beginning of your end step", "At the beginning of each end step"),
            TriggerEvent.BeginningOfCombat => scoped("At the beginning of combat on your turn", "At the beginning of each combat"), // D104 (507.1)
            TriggerEvent.Draw => scoped("Whenever you draw a card", "Whenever a player draws a card"),
            TriggerEvent.FirstMainPhase => scoped("At the beginning of your first main phase", "At the beginning of each player's first main phase"), // G1: 505.1
            TriggerEvent.RollsDice => scoped("Whenever you roll one or more dice", "Whenever a player rolls one or more dice"), // 0.3.30 (706)
            TriggerEvent.GainsLife => scoped("Whenever you gain life", "Whenever a player gains life"), // E8b (119.9)
            TriggerEvent.CastSpell => "Whenever you cast a spell",
            TriggerEvent.None => Marker,
            _ => (t.Event is TriggerEvent.EntersBattlefield or TriggerEvent.Dies or TriggerEvent.LeavesBattlefield && t.OrOn == null ? "When " : "Whenever ")
                 + def.Name + " " + EventVerbs(t, def.IsCreature || def.Types == null || def.Name == "this creature", false),
        };
        if (t.Source != null && t.Event != TriggerEvent.FirstMainPhase) when = WatcherWhen(def, t); // E1 (G1: a step trigger's source is "you")
        if (t.IfControls != null) when += $", if you control {DefNoun(t.IfControls, db)}";
        if (t.RequiresCommander) when += ", if you control your commander";
        if (t.Condition != null) when += ", if " + CondPhrase(t.Condition);
        return when;
    }

    /// <summary>E1: "Whenever another nontoken Goblin creature you control dies"; "Whenever you cast an instant or sorcery spell".</summary>
    private static string WatcherWhen(CardDefinition def, TriggerDef t)
    {
        var s = t.Source!;
        if (t.Event == TriggerEvent.CastSpell)
        {
            if (t.Nth > 0) // "Whenever an opponent casts their first noncreature spell each turn"
            {
                string nth = t.Nth switch { 1 => "first", 2 => "second", 3 => "third", 4 => "fourth", 5 => "fifth", _ => $"{t.Nth}th" };
                return $"Whenever {s.Controller switch { "you" => "you cast your", "opponent" => "an opponent casts their", _ => "a player casts their" }} {nth} {Noun(s with { Controller = null }, false)} each turn";
            }
            string who = s.Controller switch { "you" => t.OrCopied ? "you cast or copy" : "you cast", "opponent" => t.OrCopied ? "an opponent casts or copies" : "an opponent casts", _ => t.OrCopied ? "a player casts or copies" : "a player casts" };
            return $"Whenever {who} {ANoun(s with { Controller = null }, false)}";
        }
        if (t.AmountAtLeast > 0) // 0.3.42 (v0.28): "Whenever a source you control deals 5 or more damage to a player"
            return $"Whenever a source{s.Controller switch { "you" => " you control", "opponent" => " an opponent controls", _ => "" }} {EventVerbs(t, false, false)}";
        if (t.Event == TriggerEvent.LeavesGraveyard) // E9a row 6
            return $"Whenever one or more {string.Concat(L(s.Types).Select(x => x.ToLowerInvariant() + " "))}cards leave your graveyard";
        bool creature = CreatureNoun(s);
        if (!L(s.AnyOf).IsEmpty && s.AnyOf.Length == 2 && s.AnyOf.Any(x => x.Self) && s.AnyOf.FirstOrDefault(x => !x.Self) is { } rest) // E8a (and 0.3.49): "Whenever ~ or another nontoken Dwarf you control enters"
            return $"Whenever {def.Name} or {ANoun(rest, false)} {EventVerbs(t, true, false)}";
        if (t.AtLeast > 0) return $"Whenever {NumberWord(t.AtLeast)} or more {Noun(s, true)} {EventVerbs(t, creature, true)}";
        if (t.OneOrMore) return $"Whenever one or more {Noun(s, true)} {EventVerbs(t, creature, true)} at once";
        return $"Whenever {ANoun(s, false)} {EventVerbs(t, creature, false)}";
    }

    private static string TriggerSentence(CardDefinition def, TriggerDef t, CardDatabase? db)
    {
        if (t.IfChosen is { } chosen) return $"{chosen} — {TriggerSentence(def, t with { IfChosen = null }, db)}"; // D99 (607.2m)
        if (Hideaway.Keyword(t) is { } hidden) return hidden; // D110: as printed
        if (t.Chapter > 0) return TriggerWhat(def, t, db) is { } says ? $"{Sagas.Roman(t.Chapter)} — " + EndSentence(char.ToUpperInvariant(says[0]) + says[1..]) : $"{Sagas.Roman(t.Chapter)} — {Marker}"; // D118 (715.2)
        string when = TriggerWhen(def, t, db);
        string? what = TriggerWhat(def, t, db);
        if (what == null || when.Contains(Marker)) return Marker;
        if (t.Optional && !what.StartsWith("you may ", StringComparison.Ordinal)) what = MayClause(what, def.Name); // 0.3.29 (603.5)
        string x = "";
        int xi = what.IndexOf(". X is ", StringComparison.Ordinal); // a computed amount's "X is …" stays after the timing tail
        if (xi >= 0) { x = what[xi..]; what = what[..xi]; }
        if (t.DelayedUntilStep.HasValue) return $"{when}, {what} at the beginning of the next end step{x}.";
        return EndSentence($"{when}, {what}{x}") + (t.OncePerTurn != null ? " This ability triggers only once each turn." : ""); // E9a row 8
    }

    /// <summary>A sentence that ends in a quoted ability ends with the quote's own full stop (no `.".`).</summary>
    private static string EndSentence(string s) => s.EndsWith(".\"", StringComparison.Ordinal) ? s : s + ".";

    /// <summary>The effect of a triggered ability (lower-case start, no full stop), or null when it has no template.</summary>
    private static string? TriggerWhat(CardDefinition def, TriggerDef t, CardDatabase? db)
    {
        string name = def.Name;
        string? eventKind = t.Event == TriggerEvent.BecomesTarget ? "player" : t.Source != null || t.Partner != null ? "object" : "player";
        if (t is { Effect: CardEffect.CreateToken, TokenId: { } many, Pump.AmountFromEvent: true }) return CreateThatMany(many, false, db);
        if (t.Pump is { } p && t.Effect is not (CardEffect.AttachSourceTo or CardEffect.RollDice or CardEffect.MustBlock or CardEffect.ExtraCombat or CardEffect.UntapTriggerObject or CardEffect.AttachManyThenReflexive))
        {
            // A pump or grant of the trigger's own subject reads "it gets" (702.45a's bushido wording): "Whenever X blocks …, it gets +1/+1".
            if (p.Word == "self" && t.Source == null && p.Effect is CardEffect.Pump or CardEffect.GrantKeyword
                && t.Event is not (TriggerEvent.CastSpell or TriggerEvent.Upkeep or TriggerEvent.EndStep or TriggerEvent.BeginningOfCombat or TriggerEvent.Draw or TriggerEvent.FirstMainPhase or TriggerEvent.RollsDice or TriggerEvent.GainsLife))
                return EffectClause(p, "it", db, t.TargetSpec, eventKind)?.Replace("it get ", "it gets ").Replace("it gain ", "it gains ");
            return EffectClause(p, name, db, t.TargetSpec, eventKind);
        }
        string amount = t.Amount != null ? "X" : NumberWord(t.EffectValue);
        string? xTail = t.Amount != null ? " " + AmountTail(t.Amount, name)[..^1] : null;
        string? c = t.Effect switch
        {
            CardEffect.DrawCards => t.Amount != null ? "draw X cards" : t.EffectValue == 1 ? "draw a card" : $"draw {NumberWord(t.EffectValue)} cards",
            CardEffect.GainLife => t.Amount != null ? "you gain X life" : t.EffectValue == 1 ? "you gain 1 life" : $"you gain {NumberWord(t.EffectValue)} life",
            CardEffect.DamageAny => t.TargetPlayer switch
            {
                "self" => $"{name} deals {amount} damage to itself", // 0.3.30
                "you" or "eachOpponent" or "eachPlayer" => $"{name} deals {amount} damage to {PlayerSetPhrase(t.TargetPlayer)}",
                _ => null,
            },
            CardEffect.RollDice when t.Pump is { } re => re.Value == 1 ? $"roll a d{re.Sides}" : $"roll {NumberWord(re.Value)} d{re.Sides}", // 0.3.30 (706.1)
            CardEffect.AddMana when t.ManaColor is { } mc => "add " + string.Concat(Enumerable.Repeat(ManaLetter(mc), Math.Max(1, t.EffectValue))), // G1
            CardEffect.LoseLife => t.TargetPlayer switch
            {
                "eachOpponent" => $"each opponent loses {(t.Amount != null ? "X" : t.EffectValue == 1 ? "1" : NumberWord(t.EffectValue))} life",
                "eachPlayer" => $"each player loses {(t.Amount != null ? "X" : t.EffectValue == 1 ? "1" : NumberWord(t.EffectValue))} life",
                _ => $"you lose {(t.Amount != null ? "X" : t.EffectValue == 1 ? "1" : NumberWord(t.EffectValue))} life",
            },
            CardEffect.CreateToken when t.TokenId != null => "create " + TokenPhrase(t.TokenId, t.Amount != null ? int.MinValue : t.EffectValue, db), // 0.3.27
            CardEffect.Sacrifice => "sacrifice it", // 0.3.27 (701.21a)
            CardEffect.Transform => $"transform {name}", // 0.3.38 (701.27a)
            CardEffect.Search when t.Search != null => SearchCardClause(t.Search),
            CardEffect.Attach when t.TargetSpec != null => $"attach {TargetPhrase(t.TargetSpec)} to {name}", // 0.3.28 (603.3d)
            CardEffect.MustBlock when t.TargetSpec != null => $"have {TargetPhrase(t.TargetSpec)} block it this turn if able", // 0.3.42 (509.1c, D78)
            CardEffect.CastFromGraveyard when t.TargetSpec != null => $"you may cast target {Noun(ParseSelector(t.TargetSpec) with { Controller = null }, false)} from your graveyard this turn", // 0.3.42 (§6, 601.3)
            CardEffect.UntapTriggerObject => "untap it", // 0.3.42 (701.26b)
            CardEffect.AttackingCopies => "for each opponent other than defending player, you may create a token that's a copy of this creature that's tapped and attacking that player. Exile the tokens at end of combat", // 0.3.42 (702.116a)
            CardEffect.ExtraCombat => (t.Pump is { Effect: CardEffect.UntapTriggerObject } ? "untap it. " : "") + "After this phase, there is an additional combat phase", // 0.3.42 (500.8)
            CardEffect.AttachManyThenReflexive when t.TargetSpec != null && t.Pump is { GroupTargetSpec: string ag, ReflexiveTargetSpec: string rt } => // 0.3.42 (§10; 603.12)
                $"attach any number of {TargetPhrase(ag)} to {TargetPhrase(t.TargetSpec)}. When one or more {Noun(ParseSelector(ag) with { Controller = null }, true)} become attached to that creature this way, that creature deals damage equal to its power to up to one {TargetPhrase(rt)}",
            CardEffect.AttachSourceTo when t.TargetSpec == null && t.Pump?.Word == "triggerObject" => $"attach {def.Name} to it", // 0.3.53 (v0.36, D87)
            CardEffect.AttachSourceTo when t.TargetSpec != null => $"attach it to {TargetPhrase(t.TargetSpec)}"
                + (t.Pump is { Word: "chosenTarget" } cg ? $". That creature gains {AndList((cg.Keywords ?? ImmutableArray.Create(cg.Keyword ?? "")).Select(KeywordPhrase).ToList())}"
                    + (cg.Duration == "indefinite" ? "" : " until end of turn") : ""), // 0.3.35 (301.5b); 0.3.36 attach-then-grant
            _ => null,
        };
        return c == null ? null : c + (xTail ?? "") is var r && xTail != null ? c + "." + xTail : c;
    }

    // ================================================================== spells

    /// <summary>What one mode does, as its line on the card: "Destroy target artifact."</summary>
    public static string ModeText(CardDefinition card, ModeDef m, CardDatabase? db = null)
        => (m.Name != null ? m.Name + " — " : "") + (m.Spell != null ? SpellSentence(m.Spell with { SpellDiscardCount = 0 }, db) : string.Join(" ", EffectSentences(m.Ability!.Effects, card.Name, db, null, null)));
    /// <summary>700.2: "Choose one —" and its modes, one to a line. <paramref name="only"/>: the chosen modes alone (a spell or ability on the stack).</summary>
    private static string ModesText(CardDefinition card, ModalDef modal, CardDatabase? db, ImmutableArray<int>? only = null)
    {
        if (only is { } ms) return string.Join("\n", ms.Select(i => ModeText(card, modal.Modes[i], db)));
        int n = modal.Modes.Length;
        string how = (modal.Least, modal.Most) switch
        {
            (1, 1) => "one", (1, 2) when n == 2 => "one or both", (1, _) when modal.Most == n => "one or more", var (a, b) when a == b => NumberWord(a), var (a, b) => $"{NumberWord(a)} to {NumberWord(b)}",
        };
        string both = modal.MostWithCommander <= 0 ? " —" : $". If you control a commander as you cast this spell, you may choose {(modal.MostWithCommander == 2 && n == 2 ? "both" : NumberWord(modal.MostWithCommander))} instead.";
        return $"Choose {how}{both}\n" + string.Join("\n", modal.Modes.Select(m => "• " + ModeText(card, m, db)));
    }
    /// <summary>What a spell on the stack will do as it was cast (700.2f): its chosen modes, and whether the gift was promised. Null: nothing was chosen.</summary>
    public static string? AsChosen(CardDefinition def, CastChoices? choices, CardDatabase? db = null)
    {
        if (choices == null) return null;
        string s = def.Modal is { } m && choices.Modes is { } ms ? ModesText(def, m, db, ms) : "";
        if (choices.Way == Ways.Overload && def.Overloaded is { } od) s = SpellSentence(od, db); // 702.96a: what it does now
        if (choices.Way == Ways.Flashback) s = SpellSentence(def with { Flashback = null }, db) + "\nCast with flashback: exiled when it leaves the stack.";
        if (choices.Way == Ways.Sneak) s += (s == "" ? "" : "\n") + "Cast with sneak: the creature enters tapped and attacking."; // 702.190b
        if (choices.EntersWith is { } mark) s += (s == "" ? "" : "\n") + $"The creature enters with a {mark} counter on it."; // D113: public
        if (choices.X is int x) s += (s == "" ? "" : "\n") + $"X = {x}."; // 107.3a: public
        if (choices.GiftTo is int p) s += (s == "" ? "" : "\n") + $"The gift is promised to player {p}.";
        return s == "" ? null : s;
    }
    private static string SpellSentence(CardDefinition def, CardDatabase? db)
    {
        if (def.OverloadCost != null) return SpellSentence(def with { OverloadCost = null }, db) + $"\nOverload {def.OverloadCost} (You may cast this spell for its overload cost. If you do, change \"target\" in its text to \"each.\")"; // 702.96a
        if (def.Flashback is { } fb) return SpellSentence(def with { Flashback = null }, db) + (fb.Mana is { } fm ? $"\nFlashback {fm}" : $"\nFlashback—Tap an untapped {Noun(ParseSelector(fb.Tap!), false)}.")
            + " (You may cast this card from your graveyard for its flashback cost. Then exile it.)"; // 702.34a
        if (def.GiftsCard) return "Gift a card (You may promise an opponent a gift as you cast this spell. If you do, they draw a card before its other effects.)\n" + SpellSentence(def with { GiftsCard = false }, db);
        string addl = def.SpellDiscardCount <= 0 ? "" // 0.3.48 (601.2b): the additional cost comes first, as printed
            : $"As an additional cost to cast this spell, discard {(def.SpellDiscardCount == 1 ? "a card" : NumberWord(def.SpellDiscardCount) + " cards")}. ";
        if (def.Modal is { } modal) return addl + ModesText(def, modal, db);
        if (def.SpellEffects is { } sl) return ListText(sl, def.Name, db, null, null) is { } lt
            ? addl + Cap(def.AnyNumberOfTargets ? lt.Replace("exile target creature you control", "exile any number of target creatures you control") : lt) + "." : Marker; // 0.3.46 (v0.30, D81)
        string v = def.EffectAmount != null ? "X" : NumberWord(def.EffectValue);
        string life = def.EffectAmount != null ? "X" : def.EffectValue == 1 ? "1" : NumberWord(def.EffectValue);
        string? s = def.Effect switch
        {
            CardEffect.DrawCards => def.EffectAmount != null ? "Draw X cards." : def.EffectValue == 1 ? "Draw a card." : $"Draw {v} cards.",
            CardEffect.DestroyTargetCreature => $"Destroy target {def.TargetType}.", // D117: artifact, enchantment, permanent
            CardEffect.DestroyAll => "Destroy all creatures.",
            CardEffect.CantCast => "Your opponents can't cast spells this turn.", // 0.3.42 (§4)
            CardEffect.CounterTargetSpell => "Counter target spell.",
            CardEffect.GainLife => $"You gain {life} life.",
            CardEffect.DamageAny when def.TargetsRequired > 0 => def.TargetType switch
            {
                "any" => $"{def.Name} deals {v} damage to any target.", // 0.3.42 (N1): a damage spell names its subject
                "player" => $"{def.Name} deals {v} damage to target player.",
                "opponent" => $"{def.Name} deals {v} damage to target opponent.",
                _ => $"{def.Name} deals {v} damage to target creature.",
            },
            CardEffect.DamageAny when def.EffectGroupSelector != null => $"{def.Name} deals {v} damage to {EachNoun(ParseSelector(def.EffectGroupSelector))}.", // 0.3.38
            CardEffect.DamageAny when def.EffectTargetPlayer == DslVocabulary.EachCreatureOpponentsControl // G1: Easy Pickings
                => $"{def.Name} deals {v} damage to each creature your opponents control.",
            CardEffect.DamageAny => $"{def.Name} deals {v} damage to {PlayerSetPhrase(def.EffectTargetPlayer)}.",
            CardEffect.GrantKeyword when def.GrantedKeywords is { Count: > 0 } gk // G1: Concerted Care; 0.3.35 target creature
                => $"Target {(def.TargetType == "creature" ? "creature" : "artifact or creature you control")} gains {AndList(gk.Select(KeywordPhrase).ToList())} until end of turn.",
            CardEffect.Pump => $"Target creature gets {Signed(def.SpellPumpPower, def.SpellPumpToughness)}/{Signed(def.SpellPumpToughness, def.SpellPumpPower)} until end of turn.", // 0.3.35
            CardEffect.LoseLife when def.TargetsRequired > 0 => def.TargetType switch
            {
                "player" => $"Target player loses {life} life.",
                _ => $"Target opponent loses {life} life.",
            },
            CardEffect.LoseLife => def.EffectTargetPlayer switch
            {
                "eachOpponent" => $"Each opponent loses {life} life.",
                "eachPlayer" => $"Each player loses {life} life.",
                _ => $"You lose {life} life.",
            },
            CardEffect.CreateToken when def.TokenId != null => $"Create {TokenPhrase(def.TokenId, def.EffectAmount != null ? int.MinValue : def.EffectValue, db)}.",
            CardEffect.AddCounters => def.EffectValue == 1 && def.EffectAmount == null
                ? "Put a +1/+1 counter on target creature."
                : $"Put {v} +1/+1 counters on target creature.",
            CardEffect.MoveZoneTo => (def.MoveDestination, def.MoveToLibraryTop) switch
            {
                (Zone.Hand, _) => "Return target creature to its owner's hand.",
                (Zone.Graveyard, _) => "Put target creature into its owner's graveyard.",
                (Zone.Exile, _) => "Exile target creature.",
                (Zone.Library, true) => "Put target creature on top of its owner's library.",
                (Zone.Library, false) => "Put target creature on the bottom of its owner's library.",
                (Zone.Battlefield, _) => "Put target creature onto the battlefield.",
                _ => null,
            },
            CardEffect.Search when def.Search != null => Cap(SearchCardClause(def.Search)) + ".",
            CardEffect.CopyPermanent when !def.IsCreature => "Create a token that's a copy of target creature" + CopyExceptions(def) + ".",
            CardEffect.CopyPermanent => "You may have this creature enter as a copy of target creature" + CopyExceptions(def) + ".",
            CardEffect.CopySpell when def.CopyNewTargets == "choose" => "Copy target spell. You may choose new targets for the copy. The copy isn't cast.",
            CardEffect.CopySpell => "Copy target spell with the same targets. The copy isn't cast.",
            CardEffect.None when def.Replacements is { Count: > 0 } => "", // pure shield spell: the ability sentences above are the rules text
            _ => null,
        };
        if (s == null) return Marker;
        if (def.EffectAmount is { Kind: "x" } dx) return addl + WithX(s, dx);
        if (def.EffectAmount != null && s != "") s += " " + AmountTail(def.EffectAmount, def.Name);
        return addl + s;
    }

    private static string CopyExceptions(CardDefinition def)
        => (def.CopyExceptKeywords is { Count: > 0 } ? $", except it doesn't have {AndList(def.CopyExceptKeywords.Select(KeywordPhrase).ToList())}" : "")
         + (def.CopyExceptTypes is { Count: > 0 } ? $", except it isn't {OrList(def.CopyExceptTypes.ToList())}" : "")
         + (def.CopyPlusCounters > 0 ? $", with {NumberWord(def.CopyPlusCounters)} +1/+1 counters on it" : "");

    private static string PlayerSetPhrase(string? sel) => sel switch
    {
        "eachOpponent" => "each opponent",
        "eachPlayer" => "each player",
        _ => "you",
    };

    // ================================================================== tokens, amounts

    /// <summary>"a Treasure token", "two Treasure tokens", "a 5/4 red and green Dragon Spirit creature token with "When this creature
    /// deals damage, sacrifice it."" (111.4). The token's own loaded definition says what it is.</summary>
    /// <summary>0.3.48: "two tapped Treasure tokens" (the count word stays first).</summary>
    private static string TappedToken(string phrase, bool tapped)
        => !tapped ? phrase : phrase.IndexOf(' ') is int i && i > 0 ? phrase[..i] + " tapped" + phrase[i..] : "tapped " + phrase;

    /// <summary>D117: "create that many Treasure tokens": the number is the event's (603.2).</summary>
    private static string CreateThatMany(string tokenId, bool tapped, CardDatabase? db) => "create that many" + TappedToken(TokenPhrase(tokenId, int.MinValue, db), tapped)[1..];

    private static string TokenPhrase(string? tokenId, int count, CardDatabase? db)
    {
        string n = count == int.MinValue ? "X" : count == 1 ? "a" : NumberWord(count);
        string tokens = count == 1 ? "token" : "tokens";
        if (db == null || tokenId == null || !db.TryGet(tokenId, out var tok) || tok == null) return $"{(count == 1 ? "a" : n)} {tokens}";
        var subs = tok.Subtypes ?? new List<string>();
        var types = (tok.Types ?? new List<string>()).Select(x => x.ToLowerInvariant()).ToList();
        if (tok.IsCreature)
        {
            var colors = tok.Colors ?? new List<string>();
            string col = colors.Count == 0 ? "colorless" : AndList(colors.Select(ColorWord).ToList());
            string kind = string.Join(" ", new[] { col }.Concat(subs).Concat(types));
            var with = (tok.Keywords ?? new List<string>()).Select(KeywordPhrase).ToList();
            var abilities = Parts(tok, db).Where(p => p.Ref.Kind is not PartKind.Keyword).Select(p => "\"" + p.Text.Replace(tok.Name, "this creature") + "\"").ToList();
            with.AddRange(abilities);
            if (count == 1 && n == "a") n = Article(tok.Power?.ToString() ?? "a");
            return $"{n} {tok.Power}/{tok.Toughness} {kind} {tokens}" + (with.Count > 0 ? " with " + AndList(with) : "");
        }
        if (subs.Count == 0 || !subs.Contains(tok.Name)) // E8a row 9: not a predefined token (111.10), so all of it is said (111.4)
        {
            string kind = string.Join(" ", new[] { tok.Colors is { Count: > 0 } cs ? AndList(cs.Select(ColorWord).ToList()) : "colorless" }.Concat(subs).Concat(types));
            if (count == 1) n = Article(kind);
            var with = Parts(tok, db).Select(p => p.Ref.Kind is PartKind.Keyword ? p.Text : "\"" + p.Text + "\"").ToList();
            return $"{n} {kind} {tokens} named {tok.Name}" + (with.Count > 0 ? " with " + AndList(with) : "");
        }
        string noun = string.Join(" ", subs);
        if (count == 1) n = Article(noun);
        return $"{n} {noun} {tokens}";
    }

    /// <summary>0.3.45 (v0.29): a static modifyPT whose power and toughness are the same computed amount: "gets +1/+1 for each land
    /// you control", "gets +1/+1 for each point of bushido it has". Any other pair is the marker.</summary>
    private static string StaticAmountSentence(string who, string gets, string amountsJson, string tail)
    {
        using var d = JsonDocument.Parse(amountsJson);
        bool hp = d.RootElement.TryGetProperty("power", out var p), ht = d.RootElement.TryGetProperty("toughness", out var t);
        if (!hp && !ht || (hp && ht && p.GetRawText() != t.GetRawText())) return Marker;
        var am = hp ? p : t; // batch 7b: "+1/+0 for each ...": one side computed, the other 0
        string kind = am.GetProperty("kind").GetString()!;
        var a = kind == "count" ? ComputedAmount.FromJson(am) : null;
        string? each = kind switch
        {
            "count" when a!.Of != null => CountedNoun(a.Of),
            "keywordValue" when am.TryGetProperty("keyword", out var k) => $"point of {k.GetString()} it has",
            "countersOn" => $"{(am.GetProperty("counter").GetString() is "p1p1" ? "+1/+1" : am.GetProperty("counter").GetString())} counter on this permanent", // batch 7b
            "attachedTo" => $"{Noun(ParseSelector(am.GetProperty("of").GetRawText()), false)} attached to it",
            "sharesType" => $"other {Noun(ParseSelector(am.GetProperty("of").GetRawText()), false)} that shares a creature type with it",
            _ => null,
        };
        if (each == null) return Marker;
        int n = am.TryGetProperty("times", out var tm) && tm.TryGetInt32(out int tn) ? tn : 1;
        return $"{who} {gets} +{(hp ? n : 0)}/+{(ht ? n : 0)} for each {each}{tail}.";
    }

    /// <summary>0.3.39: "X is the number of Dwarves you control." (a computed amount, read when the effect is applied, 608.2h).</summary>
    private static string AmountTail(ComputedAmount a, string name)
    {
        string Stat(string? s) => s switch { "manaValue" => "mana value", null => "power", _ => s };
        string? phrase = a.Kind switch
        {
            "count" when a.Of != null => (a.Times != 1 ? $"{NumberWord(a.Times)} times " : "") + "the number of " + Noun(a.Of, true),
            Sagas.WhoControl when a.Of != null => $"the number of opponents who control {ANoun(a.Of, false)}", // D118
            "greatest" when a.Of != null => $"the greatest {Stat(a.Stat)} among {Noun(a.Of, true)}",
            "total" when a.Of != null => $"the total {Stat(a.Stat)} of {Noun(a.Of, true)}",
            "discardedThisWay" => "the number of cards discarded this way", // E10
            "destroyedThisWay" => "the number of permanents destroyed this way", // E9b (608.2h)
            "diceResult" => "the result", // 0.3.51 (706.2)
            "statOf" => a.Ref == "source" ? $"{name}'s {Stat(a.Stat)}" : a.Ref == "triggerObject" ? $"that creature's {Stat(a.Stat)}" : $"the target's {Stat(a.Stat)}", // 0.3.46: triggerObject
            _ => null,
        };
        return phrase == null ? Marker : $"X is {phrase}.";
    }

    // ================================================================== nouns from selectors

    internal static Selector ParseSelector(string json)
    {
        using var d = JsonDocument.Parse(json);
        return Selectors.Parse(d.RootElement);
    }

    private static readonly Selector NoWords = ParseSelector("{}");
    private static ImmutableArray<T> L<T>(ImmutableArray<T> a) => a.IsDefault ? ImmutableArray<T>.Empty : a;

    /// <summary>"a target" phrase from a chosen-target selector (603.3d): "target Equipment you control with mana value 2 or 3",
    /// "any target that isn't a Dragon".</summary>
    private static string TargetPhrase(string spec)
    {
        var s = ParseSelector(spec);
        if (s.Of == "any") return "any target" + PostModifiers(s, false, false);
        if (s.Of == "player") return s.Controller == "opponent" ? "target opponent" : "target player";
        return s.Other ? "another target " + Noun(s with { Other = false }, false) : "target " + Noun(s, false); // 0.3.53
    }

    /// <summary>A selector as a noun phrase, without an article: "basic Plains card", "Dwarves you control", "creature you control with
    /// <summary>"each creature your opponents control" (Oracle's wording after "each"; "target creature an opponent controls" keeps
    /// the singular).</summary>
    /// <summary>D96: a sentence that says X, for "X plus one" and "twice X".</summary>
    private static string WithX(string s, ComputedAmount a) => a is { Plus: 0, Times: 1 } ? s : System.Text.RegularExpressions.Regex.Replace(s, "\\bX\\b", XPhrase(a));
    private static string XPhrase(ComputedAmount a) => (a.Times == 1 ? "X" : a.Times == 2 ? "twice X" : NumberWord(a.Times) + " times X") + (a.Plus > 0 ? " plus " + NumberWord(a.Plus) : "");
    private static string RevealText(AbilityEffect e, LookTake t)
        => t.All ? $"reveal the top {(e.Amount is { } n ? XPhrase(n) : NumberWord(e.Value))} cards of your library, put all {AndList(t.Each.Select(f => Noun(ParseSelector(f), false, false)[..^" card".Length]).ToList())} cards from among them into your hand, "
            + "then put the rest on the bottom of your library in a random order" // D103
        : $"reveal the top {(e.Amount is { } a ? XPhrase(a) : NumberWord(e.Value))} cards of your library, then choose {string.Join(" and/or ", t.Each.Select(f => Noun(ParseSelector(f), false, false)).Select(n => Article(n) + " " + n))} from among them; "
            + "put those cards into your hand" + (t.OrBattlefield is { } c ? $" (if X is {c.RightN} or more, onto the battlefield or into your hand)" : "") + " and the rest on the bottom of your library in a random order";
    /// <summary>D117: the noun after "each": "other Human you control".</summary>
    private static string CountedNoun(Selector s) => (s.Other ? "other " : "") + Noun(s, false);
    internal static string EachNoun(Selector s)
    {
        if (!s.AnyOf.IsDefaultOrEmpty && s.Types.IsDefaultOrEmpty) return string.Join(" and ", s.AnyOf.Select(m => EachNoun(m with { Of = s.Of, Other = s.Other || m.Other }))); // D96: "each creature without flying and each planeswalker"
        string n = CountedNoun(s);
        return "each " + (s.Controller == "opponent" && n.EndsWith(" an opponent controls", StringComparison.Ordinal)
            ? n[..^" an opponent controls".Length] + " your opponents control" : n);
    }

    /// power 4 or greater", "other creatures your opponents control". <paramref name="ctl"/>: say who controls it.</summary>
    internal static string Noun(Selector s, bool plural, bool ctl = true)
    {
        if (s.SharesTypeWithCommander) return Noun(s with { SharesTypeWithCommander = false }, plural, ctl) + (plural ? " that share" : " that shares") + " a creature type with your commander"; // D97
        if (s.Relation == "host") return plural ? "equipped creatures" : "equipped creature";
        if (s.Self) return plural ? "these" : "it";
        if (L(s.Subtypes).Any(x => x.StartsWith(Selectors.ChosenPrefix, StringComparison.Ordinal))) // batch 7b: "creatures you control of the chosen type"
            return Noun(s with { Subtypes = s.Subtypes.Where(x => !x.StartsWith(Selectors.ChosenPrefix, StringComparison.Ordinal)).ToImmutableArray() }, plural, ctl) + " of the chosen type";
        var pre = new List<string>();
        if (s.Other && plural) pre.Add("other");
        if (s.Historic is bool hs) pre.Add(hs ? "historic" : "nonhistoric"); // E9a (700.6)
        if (s.Colorless is bool cl) pre.Add(cl ? "colorless" : "colored"); // D110
        if (s.Attacking == true) pre.Add("attacking");
        pre.AddRange(L(s.State)); // D97, D127
        bool stateOnly = !L(s.AnyOf).IsEmpty && s.AnyOf.All(m => !L(m.State).IsEmpty && m with { State = default } == NoWords);
        if (stateOnly) pre.Add(OrList(s.AnyOf.Select(m => string.Join(" ", m.State)).ToList())); // "attacking or blocking creature"
        if (s.Token == false) pre.Add("nontoken");
        pre.AddRange(L(s.Colors).Select(ColorWord));
        pre.AddRange(L(s.NotColors).Select(x => "non" + ColorWord(x))); // D127
        pre.AddRange(L(s.Supertypes).Select(x => x.ToLowerInvariant()));
        pre.AddRange(L(s.NotSupertypes).Select(x => "non" + x.ToLowerInvariant()));
        pre.AddRange(L(s.NotTypes).Select(x => "non" + x.ToLowerInvariant()));
        // The head: subtypes, then card types, then the object word; the last slot takes the plural (each of its alternatives).
        var slots = new List<List<string>>();
        if (!L(s.AnyOf).IsEmpty && !stateOnly) slots.Add(s.AnyOf.Select(x => Noun(x with { Controller = null, Of = s.Of == "card" || s.Of == "spell" ? "permanent" : x.Of }, false, false)).ToList());
        else
        {
            foreach (var st in L(s.Subtypes)) slots.Add(new List<string> { st });
            if (!L(s.AnySubtypes).IsEmpty) slots.Add(s.AnySubtypes.ToList());
            // "a Mountain", not "a Mountain land": a basic land type names the land (205.3i).
            bool landBySubtype = L(s.Types).SequenceEqual(new[] { "Land" }) && !L(s.Subtypes).IsEmpty && s.Subtypes.All(x => x is "Plains" or "Island" or "Swamp" or "Mountain" or "Forest");
            if (!landBySubtype) foreach (var ty in L(s.Types)) slots.Add(new List<string> { ty.ToLowerInvariant() });
            if (!L(s.AnyTypes).IsEmpty) slots.Add(s.AnyTypes.Select(x => x.ToLowerInvariant()).ToList());
        }
        if (s.Commander == true)
        {
            if (slots.Count == 0 || (slots.Count == 1 && slots[0].Count == 1 && slots[0][0] == "creature")) slots = new List<List<string>> { new() { "commander" } };
        }
        string of = s.Of ?? "permanent";
        if (of is "card" or "spell") slots.Add(new List<string> { of });
        else if (of == "player") slots = new List<List<string>> { new() { s.Controller == "opponent" ? "opponent" : "player" } };
        else if (slots.Count == 0) slots.Add(new List<string> { "permanent" });
        if (s.Token == true) slots.Add(new List<string> { "token" });
        if (plural) slots[^1] = slots[^1].Select(Plural).ToList();
        var words = pre.Concat(slots.Select(sl => plural && !L(s.AnyTypes).IsEmpty && ReferenceEquals(sl, slots[^1]) ? AndList(sl) : OrList(sl))).ToList(); // "artifacts and creatures you control"
        string noun = string.Join(" ", words);
        if (s.Name != null) noun += " named " + s.Name;
        if (ctl && of != "player")
            noun += s.Controller switch { "you" => " you control", "opponent" => plural ? " your opponents control" : " an opponent controls", _ => "" };
        return noun + PostModifiers(s, plural, s.Commander == true && slots.Count > 1);
    }

    /// <summary>The noun with its article: "a Dwarf you control", "an Aura or Equipment card", "another legendary creature you control".</summary>
    internal static string ANoun(Selector s, bool plural, bool ctl = true)
    {
        if (s.Relation == "host") return "equipped creature";
        if (s.Self) return "it";
        if (s.Other) return "another " + Noun(s with { Other = false }, false, ctl);
        string n = Noun(s, false, ctl);
        return Article(n) + " " + n;
    }

    private static string PostModifiers(Selector s, bool plural, bool commander)
    {
        var post = new List<string>();
        string that = plural ? "that are" : "that's";
        if (!L(s.AnyColors).IsEmpty) post.Add($"{that} {OrList(s.AnyColors.Select(ColorWord).ToList())}");
        if (commander) post.Add($"{that} {(plural ? "commanders" : "a commander")}");
        if (!L(s.Stats).IsEmpty) post.Add("with " + StatsPhrase(s.Stats));
        if (!L(s.Keywords).IsEmpty) post.Add("with " + AndList(s.Keywords.Select(KeywordPhrase).ToList()));
        if (!L(s.AnyKeywords).IsEmpty) post.Add("with " + OrList(s.AnyKeywords.Select(KeywordPhrase).ToList()));
        if (!L(s.NotKeywords).IsEmpty) post.Add("without " + OrList(s.NotKeywords.Select(KeywordPhrase).ToList()));
        if (s.AttachedBy != null) post.Add($"{that} {AttachedWord(s.AttachedBy)}");
        if (!L(s.NotSubtypes).IsEmpty)
            post.Add(plural ? "that aren't " + OrList(s.NotSubtypes.Select(Plural).ToList())
                : "that isn't " + OrList(s.NotSubtypes.Select(x => Article(x) + " " + x).ToList()));
        if (s.SharesWithHost is { } sh) post.Add($"that {(plural ? "share" : "shares")} a {(sh == EquipmentRules.Color ? "color" : "creature type")} with equipped creature"); // D103
        if (s.AttackedThisTurn == true) post.Add("that attacked this turn");
        return post.Count == 0 ? "" : " " + string.Join(" ", post);
    }

    /// <summary>attachedBy: "enchanted or equipped" (Aura / Equipment), else "with an attached &lt;noun&gt;".</summary>
    private static string AttachedWord(Selector a)
    {
        var subs = L(a.AnySubtypes).Concat(L(a.Subtypes)).ToList();
        if (subs.Count > 0 && subs.All(x => x is "Aura" or "Equipment") && L(a.Types).IsEmpty)
            return OrList(subs.Select(x => x == "Aura" ? "enchanted" : "equipped").Distinct().ToList());
        return "with an attached " + Noun(a with { Controller = null }, false, false);
    }

    /// <summary>"power 4 or greater", "mana value 2 or 3" (every test holds).</summary>
    private static string StatsPhrase(ImmutableArray<StatTest> stats)
    {
        var parts = new List<string>();
        foreach (var g in stats.GroupBy(x => x.Stat))
        {
            string name = g.Key == "manaValue" ? "mana value" : g.Key;
            var ge = g.FirstOrDefault(x => x.Op == ">="); var le = g.FirstOrDefault(x => x.Op == "<=");
            if (ge != null && le != null && g.Count() == 2)
            {
                parts.Add(le.Value == ge.Value ? $"{name} {ge.Value}" : le.Value == ge.Value + 1 ? $"{name} {ge.Value} or {le.Value}" : $"{name} {ge.Value} to {le.Value}");
                continue;
            }
            foreach (var x in g)
                parts.Add(x.Op switch
                {
                    ">=" => $"{name} {x.Value} or greater", "<=" => $"{name} {x.Value} or less", ">" => $"{name} greater than {x.Value}",
                    "<" => $"{name} less than {x.Value}", "!=" => $"{name} other than {x.Value}", _ => $"{name} {x.Value}",
                });
        }
        return string.Join(" and ", parts);
    }

    /// <summary>A definition named by id (activateIf/ifControls/whileControls): "a Lotus Petal" by its loaded name.</summary>
    private static string DefNoun(string id, CardDatabase? db)
    {
        string n = db != null && db.TryGet(id, out var d) && d != null ? d.Name : id.Replace('_', ' ');
        return Article(n) + " " + n;
    }

    private static readonly Dictionary<string, string> IrregularPlurals = new(StringComparer.Ordinal)
    {
        ["Dwarf"] = "Dwarves", ["Elf"] = "Elves", ["Wolf"] = "Wolves", ["Thief"] = "Thieves", ["Mouse"] = "Mice", ["Ox"] = "Oxen",
        ["Fungus"] = "Fungi", ["Samurai"] = "Samurai", ["Equipment"] = "Equipment", ["Plains"] = "Plains", ["Sheep"] = "Sheep",
        ["Moonfolk"] = "Moonfolk", ["Kithkin"] = "Kithkin", ["Merfolk"] = "Merfolk", ["Cyclops"] = "Cyclopes", ["Sphinx"] = "Sphinxes",
    };

    internal static string Plural(string w)
    {
        if (IrregularPlurals.TryGetValue(w, out var p)) return p;
        if (w.EndsWith("s", StringComparison.Ordinal) || w.EndsWith("x", StringComparison.Ordinal) || w.EndsWith("ch", StringComparison.Ordinal) || w.EndsWith("sh", StringComparison.Ordinal)) return w + "es";
        if (w.Length > 1 && w.EndsWith("y", StringComparison.Ordinal) && !"aeiou".Contains(w[^2])) return w[..^1] + "ies";
        return w + "s";
    }

    // ================================================================== small words

    private static string ColorWord(string c) => c switch
    {
        "W" => "white", "U" => "blue", "B" => "black", "R" => "red", "G" => "green", "C" => "colorless",
        _ => c.ToLowerInvariant(),
    };

    /// <summary>G1: "a", "a and b", "a, b, and c".</summary>
    private static string AndList(List<string> xs) => xs.Count switch
    { 0 => "", 1 => xs[0], 2 => xs[0] + " and " + xs[1], _ => string.Join(", ", xs.Take(xs.Count - 1)) + ", and " + xs[^1] };

    /// <summary>"a", "a or b", "a, b, or c".</summary>
    private static string OrList(List<string> xs) => xs.Count switch
    { 0 => "", 1 => xs[0], 2 => xs[0] + " or " + xs[1], _ => string.Join(", ", xs.Take(xs.Count - 1)) + ", or " + xs[^1] };

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string ManaLetter(ManaColor c) => c switch
    {
        ManaColor.White => "{W}",
        ManaColor.Blue => "{U}",
        ManaColor.Black => "{B}",
        ManaColor.Red => "{R}",
        ManaColor.Green => "{G}",
        _ => "{C}",
    };

    private static string Article(string word)
    {
        if (string.IsNullOrEmpty(word)) return "a";
        char c = char.ToLowerInvariant(word[0]);
        if (word.StartsWith("one", StringComparison.OrdinalIgnoreCase) || word.StartsWith("uni", StringComparison.OrdinalIgnoreCase)) return "a";
        return "aeiou8".Contains(c) || word.StartsWith("11", StringComparison.Ordinal) || word.StartsWith("18", StringComparison.Ordinal) ? "an" : "a";
    }

    internal static string NumberWord(int n) => n switch
    {
        int.MinValue => "X",
        0 => "zero", 1 => "one", 2 => "two", 3 => "three", 4 => "four",
        5 => "five", 6 => "six", 7 => "seven", 8 => "eight", 9 => "nine",
        10 => "ten", 11 => "eleven", 12 => "twelve",
        _ => n.ToString(),
    };
}
