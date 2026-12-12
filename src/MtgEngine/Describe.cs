using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.Text.Json;
// Deterministic plain-English renderer for Card DSL v0.1 documents.
// The card compiler diffs this output against oracle text: every supported
// node has exactly one template, templates are stable (fixed order, fixed
// wording, numbers as words), and unsupported cards render their reason
// instead of failing. No engine state, no randomness.
namespace MtgEngine;

public static class Describe
{
    public sealed record CardText(string Id, string Name, string Outcome, string Text);

    /// <summary>Render one loaded card definition. Never throws for loader output.</summary>
    public static string Card(CardDefinition def, CardDatabase? db = null)
    {
        var lines = new List<string> { Header(def) };
        if (!def.Supported)
        {
            lines.Add("Unsupported: " + (def.UnsupportedReason ?? "unsupported"));
            return string.Join("\n", lines);
        }
        foreach (var s in BodySentences(def, db)) lines.Add(s);
        return string.Join("\n", lines);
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

    // --- rendering ---

    private static string Header(CardDefinition def)
    {
        string cost = def.Cost != null ? " " + def.Cost.ToString() : "";
        return $"{def.Name}{cost} — {def.TypeLine}";
    }

    private static IEnumerable<string> BodySentences(CardDefinition def, CardDatabase? db)
    {
        var out_ = new List<string>();
        if (def.EntersTapped) out_.Add($"{def.Name} enters the battlefield tapped.");
        foreach (var kw in def.Keywords ?? Enumerable.Empty<string>())
            out_.Add(KeywordSentence(def, kw));
        if (def.Statics != null)
            foreach (var s in def.Statics)
                out_.Add(StaticSentence(def, s));
        // H1 (0.3.15, walkthrough 2026-11-27 §5): basic land types print their intrinsic mana as Oracle reminder text, in printed
        // order ("({T}: Add {R} or {W}.)"); a folded spelled-out copy is not printed twice; any other printed mana ability is.
        var basicColors = (def.Types ?? new List<string>()).Contains("Land", StringComparer.OrdinalIgnoreCase)
            ? (def.Subtypes ?? new List<string>()).Select(EffectHooks.BasicLandTypeColor).Where(c => c != null).Select(c => ManaLetter(c!.Value)).Distinct().ToList()
            : new List<string>();
        if (basicColors.Count > 0)
            out_.Add("({T}: Add " + (basicColors.Count == 1 ? basicColors[0]
                : basicColors.Count == 2 ? basicColors[0] + " or " + basicColors[1]
                : string.Join(", ", basicColors.Take(basicColors.Count - 1)) + ", or " + basicColors[^1]) + ".)");
        if (def.Produces.HasValue && !def.ProducesIsIntrinsic)
            out_.Add("{T}: Add " + ManaLetter(def.Produces.Value) + ".");
        if (def.Replacements != null)
            foreach (var r in def.Replacements)
                out_.Add(ReplacementSentence(def, r, db));
        foreach (var t in def.Triggers ?? Enumerable.Empty<TriggerDef>())
            out_.Add(t.Amount is ComputedAmount ta ? TriggerSentence(def, t with { EffectValue = X }) + $" X is {ta.Describe()}." : TriggerSentence(def, t)); // 0.3.25
        if (def.IsSpell || def.Effect is CardEffect.CopyPermanent or CardEffect.CopySpell)
        {
            var ss = def.EffectAmount is ComputedAmount sa ? SpellSentence(def with { EffectValue = X }, db) + $" X is {sa.Describe()}." : SpellSentence(def, db);
            if (!string.IsNullOrEmpty(ss)) out_.Add(ss);
        }
        return out_;
    }

    private static string StaticSentence(CardDefinition def, StaticDef s)
    {
        string who = s.Target switch
        {
            "otherCreaturesYouControl" => "Other creatures you control",
            "creaturesYouControl" => "Creatures you control",
            "eachCreature" => "All creatures",
            "equippedCreature" => "Equipped creature", // AE (301.5a)
            "self" => def.Name, // 0.3.36 (Konda's Hatamoto)
            _ => "Creatures",
        };
        bool one = s.Target is "equippedCreature" or "self";
        string tail = s.Duration switch
        {
            "untilEndOfTurn" => " until end of turn",
            "whileSourceRemains" => $" for as long as {def.Name} remains on the battlefield",
            "asLongAs" when s.WhileRequiresCommander => " as long as you control your commander",
            "asLongAs" when s.WhileControlsDef != null => $" as long as you control {Article(s.WhileControlsDef)} {s.WhileControlsDef}",
            "asLongAs" when s.WhileCond != null => " " + WhilePhrase(s.WhileCond), // 0.3.36
            "asLongAs" => "",
            _ => "",
        };
        string sentence = s.Node switch
        {
            "grantKeyword" when (s.Keyword ?? "").Contains(':') || s.Target == "self" => $"{who} {(one ? "has" : "have")} {KeywordPhrase(s.Keyword ?? "")}{tail}.", // 0.3.36: parameterised keywords
            "grantAbility" when s.GrantIndex is int gi && def.GrantedAbilities is { } ga && gi < ga.Count =>
                $"{who} {(one ? "has" : "have")} \"{GrantedText(ga[gi])}\"{tail}.", // 0.3.36 (113.10)
            "pump" or "modifyPT" => $"{who} get {Signed(s.Power)}/{Signed(s.Toughness)}{tail}.",
            "definePT" => $"{who} have base power and toughness {s.Power}/{s.Toughness}{tail}.",
            "setPT" => $"{who} become {s.Power}/{s.Toughness}{tail}.",
            "grantKeyword" => $"{who} have {s.Keyword}{tail}.",
            "removeKeyword" => $"{who} lose {s.Keyword}{tail}.",
            "removeAllAbilities" => $"{who} lose all abilities{tail}.",
            "changeTypes" => $"{who} {ChangeTypesPhrase(s)}{tail}.",
            "changeColors" => $"{who} become {string.Join(" and ", s.Colors ?? new List<string>())}{tail}.",
            "setController" => $"{who} are controlled by {s.Player}{tail}.",
            _ => $"{who} get {Signed(s.Power)}/{Signed(s.Toughness)}{tail}.",
        };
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
            "host" when sel != null => "as long as equipped creature is " + (sel.Commander == true ? "a commander" : Article(SelectorNoun(sel, false)) + " " + SelectorNoun(sel, false)),
            "controls" when sel != null => $"as long as you control {Article(SelectorNoun(sel, false))} {SelectorNoun(sel, false)}",
            _ => "as long as a condition holds",
        };
    }

    private static string GrantedText(GrantedAbility g)
        => g.Trigger != null ? TriggerSentence(new CardDefinition("", "this creature", "", null, null, null, ""), g.Trigger)
            : g.Activated is { } a && a.Text != "" ? a.Text : "an activated ability";

    /// <summary>0.3.36: a keyword in running text: "protection from black", "nonbasic landwalk", "ward {2}".</summary>
    internal static string KeywordPhrase(string kw)
    {
        if (kw.StartsWith("protection:", StringComparison.Ordinal))
        {
            string q = kw["protection:".Length..];
            return q == "outsideCommanderIdentity" ? "protection from each color that's not in your commander's color identity"
                : "protection from " + q switch { "W" => "white", "U" => "blue", "B" => "black", "R" => "red", "G" => "green", _ => q };
        }
        if (kw.StartsWith("landwalk:", StringComparison.Ordinal))
        {
            try
            {
                using var d = JsonDocument.Parse(kw["landwalk:".Length..]);
                var sel = Selectors.Parse(d.RootElement);
                string pre = sel.NotSupertypes.IsDefaultOrEmpty ? "" : string.Join(" ", sel.NotSupertypes.Select(x => "non" + x.ToLowerInvariant())) + " ";
                string sub = sel.Subtypes.IsEmpty ? "land" : string.Join(" ", sel.Subtypes).ToLowerInvariant();
                return pre + sub + "walk";
            }
            catch (JsonException) { return "landwalk"; }
        }
        if (kw.StartsWith("ward:", StringComparison.Ordinal)) return "ward " + kw["ward:".Length..];
        return kw switch { Keywords.CantBeBlocked => "\"can't be blocked\"", _ => kw.Replace('_', ' ') };
    }

    private static string Signed(int n) => n >= 0 ? $"+{n}" : $"{n}";

    /// <summary>One deterministic sentence per replacement ability:
    /// "If {trigger}, instead {instead}{duration tail}."</summary>
    private static string ReplacementSentence(CardDefinition def, ReplacementDef r, CardDatabase? db = null)
    {
        if (r.ReplacesEvent == DslVocabulary.EntryEvent) // C1: "This enters tapped unless you control two or more basic lands."
        {
            string how = r.InsteadNode switch
            {
                "enterTapped" => "tapped",
                "enterUntapped" => "untapped",
                "enterWithCounters" => $"with {(r.InsteadAmount == 1 ? "a" : NumberWord(r.InsteadAmount))} +1/+1 counter{(r.InsteadAmount == 1 ? "" : "s")} on it",
                _ => "modified",
            };
            return $"{def.Name} enters {how}{(r.Unless != null ? " unless " + UnlessPhrase(r.Unless) : "")}.";
        }
        string trigger = r.ReplacesEvent switch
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
            _ => "an event would happen",
        };
        string instead = r.InsteadNode switch
        {
            "skip" => "that doesn't happen",
            "moveZone" => MoveInsteadPhrase(r.InsteadDestination) + " instead",
            "preventDamage" => r.PreventAll ? "prevent all of that damage" : $"prevent {r.InsteadAmount} of that damage", // 0.3.31: "all"
            "draw" => $"draw {r.InsteadAmount} card{(r.InsteadAmount == 1 ? "" : "s")} instead",
            "gainLife" => r.InsteadDoubles ? "gain twice that much life instead" : $"gain {r.InsteadAmount} life instead",
            "createToken" => CreateTokenInsteadPhrase(def, r, db),
            _ => "replace it",
        };
        string tail = r.Duration switch
        {
            "untilEndOfTurn" => " until end of turn",
            "whileSourceRemains" => $" for as long as {def.Name} remains on the battlefield",
            "asLongAs" when r.WhileRequiresCommander => " as long as you control your commander",
            "asLongAs" when r.WhileControlsDef != null => $" as long as you control {Article(r.WhileControlsDef)} {r.WhileControlsDef}",
            _ => "",
        };
        if (r.WhileTurn != null) return $"During {(r.WhileTurn == "you" ? "your turn" : "each opponent's turn")}, if {trigger}, {instead}."; // 0.3.31: the turn gate
        return $"If {trigger}, {instead}{tail}.";
    }

    private static string UnlessPhrase(EntryCondition c) => c.Kind switch
    {
        "any" => string.Join(" or ", c.Of!.Select(UnlessPhrase)),
        "not" => "it is not the case that " + UnlessPhrase(c.Of![0]),
        "opponents" => "you have " + (c.AtLeast == 1 ? "an opponent" : NumberWord(c.AtLeast) + " or more opponents"), // 0.3.38 (800.4a)
        _ => "you control " + (c.AtLeast == 1 ? "a" : NumberWord(c.AtLeast) + " or more") + " " + SelectorNoun(c.Selector!, c.AtLeast > 1),
    };

    private static string SelectorNoun(Selector s, bool plural)
    {
        var words = new List<string>();
        if (s.Other) words.Add("other");
        words.AddRange(s.Supertypes.Select(x => x.ToLowerInvariant()));
        words.AddRange(s.Subtypes);
        words.AddRange(s.Types.Select(x => x.ToLowerInvariant()));
        if (s.Types.IsEmpty && s.Subtypes.IsEmpty) words.Add("permanent");
        string noun = string.Join(" ", words);
        if (plural) noun += "s";
        if (!s.NotTypes.IsEmpty) noun += " that aren't " + string.Join(" or ", s.NotTypes.Select(x => x.ToLowerInvariant()));
        if (!s.NotSubtypes.IsEmpty) noun += " that aren't " + string.Join(" or ", s.NotSubtypes);
        return noun;
    }

    private static string CreateTokenInsteadPhrase(CardDefinition def, ReplacementDef r, CardDatabase? db)
    {
        // Token TypeLine is loader-generated ("Creature — Soldier Scout"):
        // subtypes ride after the em dash. Falls back to a count-only shape
        // when the database is unavailable (check-card single-card reports).
        string count = r.InsteadAmount == 1 ? "a" : NumberWord(r.InsteadAmount);
        string plural = r.InsteadAmount == 1 ? "token" : "tokens";
        if (db != null && r.InsteadTokenId != null && db.TryGet(r.InsteadTokenId, out var tok) && tok != null)
        {
            string sub = tok.TypeLine.Contains('—') ? tok.TypeLine.Split('—')[1].Trim() : "";
            string kind = (sub.Length > 0 ? sub + " " : "") + "creature";
            string kw = tok.Keywords is { Count: > 0 } ? " with " + string.Join(", ", tok.Keywords) : "";
            return $"create {count} {tok.Power}/{tok.Toughness} {kind} {plural}{kw} instead";
        }
        return $"create {count} creature {plural} instead";
    }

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

    private static string ChangeTypesPhrase(StaticDef s)
    {
        var adds = new List<string>();
        adds.AddRange(s.AddTypes ?? Enumerable.Empty<string>());
        adds.AddRange(s.AddSubtypes ?? Enumerable.Empty<string>());
        var rems = new List<string>();
        rems.AddRange(s.RemoveTypes ?? Enumerable.Empty<string>());
        rems.AddRange(s.RemoveSubtypes ?? Enumerable.Empty<string>());
        if (adds.Count > 0 && rems.Count > 0)
            return $"are {string.Join(" ", adds)} and lose {string.Join(" ", rems)}";
        if (adds.Count > 0) return $"are {string.Join(" ", adds)} in addition to their other types";
        return $"lose {string.Join(" ", rems)}";
    }

    private static string KeywordSentence(CardDefinition def, string kw) => kw switch
    {
        Keywords.Flying => "Flying.",
        Keywords.Reach => "Reach.",
        Keywords.FirstStrike => "First strike.",
        Keywords.DoubleStrike => "Double strike.",
        Keywords.Deathtouch => "Deathtouch.",
        Keywords.Trample => "Trample.",
        Keywords.Lifelink => "Lifelink.",
        Keywords.Vigilance => "Vigilance.",
        Keywords.Haste => "Haste.",
        Keywords.Menace => "Menace.",
        Keywords.Defender => "Defender.",
        Keywords.Indestructible => "Indestructible.",
        Keywords.Hexproof => "Hexproof.",
        Keywords.Flash => "Flash.",
        Keywords.CantAttack => $"{def.Name} can't attack.",
        Keywords.CantBlock => $"{def.Name} can't block.",
        Keywords.Ward => def.WardCost != null ? $"Ward {def.WardCost}." : "Ward.",
        Keywords.Shroud => "Shroud.", // 0.3.36
        Keywords.CantBeBlocked => $"{def.Name} can't be blocked.", // 0.3.36
        _ when kw.Contains(':') => char.ToUpperInvariant(KeywordPhrase(kw)[0]) + KeywordPhrase(kw)[1..] + ".", // 0.3.36: protection, landwalk
        _ => kw + ".",
    };

    private static string GroupNoun(string json)
    {
        using var d = JsonDocument.Parse(json);
        var sel = Selectors.Parse(d.RootElement);
        return SelectorNoun(sel, true) + (sel.Controller == "you" ? " you control" : sel.Controller == "opponent" ? " your opponents control" : "");
    }

    /// <summary>E1: "Whenever another nontoken Goblin creature you control dies".</summary>
    private static string WatcherWhen(TriggerDef t)
    {
        var s = t.Source!;
        var words = new List<string>();
        if (s.Other) words.Add("another");
        if (s.Token == false) words.Add("nontoken");
        words.AddRange(s.Supertypes.Select(x => x.ToLowerInvariant()));
        words.AddRange(s.Subtypes);
        words.AddRange(s.Types.Select(x => x.ToLowerInvariant()));
        if (s.Types.IsEmpty && s.Subtypes.IsEmpty) words.Add("permanent");
        if (s.Token == true) words.Add("token");
        string noun = string.Join(" ", words);
        if (s.Relation == "host") noun = "the permanent this is attached to";
        string ctl = s.Controller switch { "you" => " you control", "opponent" => " an opponent controls", _ => "" };
        string verb = string.Join(" or ", t.AllEvents().Select(VerbOf)); // 0.3.26: several events
        if (t.OrOn != null) return $"Whenever {(s.Other ? "" : "a ")}{noun}{ctl} {verb}";
        if (t.OneOrMore) return $"Whenever one or more {noun}{ctl} {(verb == "dies" ? "die" : verb == "enters" ? "enter" : "leave the battlefield")} at once";
        string art = s.Other || noun.StartsWith("the ") ? "" : (noun.Length > 0 && "aeiou".Contains(noun[0]) ? "an " : "a ");
        return $"Whenever {art}{noun}{ctl} {verb}";
    }

    /// <summary>G1: one mana symbol per color (105.1).</summary>
    private static string ManaSymbol(ManaColor c) => c switch
    { ManaColor.White => "W", ManaColor.Blue => "U", ManaColor.Black => "B", ManaColor.Red => "R", ManaColor.Green => "G", _ => "C" };

    /// <summary>G1: "a", "a and b", "a, b, and c".</summary>
    private static string AndList(List<string> xs) => xs.Count switch
    { 1 => xs[0], 2 => xs[0] + " and " + xs[1], _ => string.Join(", ", xs.Take(xs.Count - 1)) + ", and " + xs[^1] };

    /// <summary>0.3.28: a triggered ability's chosen-target selector as a noun phrase ("Equipment you control with mana value 2 to 3").</summary>
    private static string TargetNoun(string spec)
    {
        using var d = System.Text.Json.JsonDocument.Parse(spec);
        var r = d.RootElement;
        var words = new List<string>();
        if (r.TryGetProperty("supertypes", out var sup) && sup.ValueKind == System.Text.Json.JsonValueKind.Array) // 0.3.35: "legendary creature"
            words.AddRange(sup.EnumerateArray().Select(x => (x.GetString() ?? "").ToLowerInvariant()));
        foreach (var f in new[] { "subtypes", "types" })
            if (r.TryGetProperty(f, out var a) && a.ValueKind == System.Text.Json.JsonValueKind.Array)
                words.AddRange(a.EnumerateArray().Select(x => f == "types" ? (x.GetString() ?? "").ToLowerInvariant() : x.GetString() ?? "")); // 0.3.35: card types lower-case (205.2a words)
        string noun = words.Count == 0 ? "permanent" : string.Join(" ", words);
        if (r.TryGetProperty("controller", out var c) && c.GetString() == "you") noun += " you control";
        if (r.TryGetProperty("stats", out var st) && st.ValueKind == System.Text.Json.JsonValueKind.Array)
            noun += " with " + string.Join(" and ", st.EnumerateArray().Select(x =>
            {
                string stat = x.GetProperty("stat").GetString() == "manaValue" ? "mana value" : x.GetProperty("stat").GetString()!;
                string op = x.GetProperty("op").GetString() switch { "<=" => "or less", ">=" => "or greater", _ => "" };
                return $"{stat} {x.GetProperty("value").GetInt32()}{(op == "" ? "" : " " + op)}";
            }));
        return noun;
    }

    /// <summary>0.3.26: the third-person verb of an object event.</summary>
    private static string VerbOf(TriggerEvent e) => e switch
    {
        TriggerEvent.Dies => "dies", TriggerEvent.LeavesBattlefield => "leaves the battlefield", TriggerEvent.Attacks => "attacks",
        TriggerEvent.DealsDamage => "deals damage", TriggerEvent.Blocks => "blocks", TriggerEvent.BecomesBlocked => "becomes blocked",
        TriggerEvent.IsDealtDamage => "is dealt damage", _ => "enters",
        // (RollsDice is a player event, not an object event: it has no verb here)
    };

    private static string TriggerSentence(CardDefinition def, TriggerDef t)
    {
        string when = t.OrOn != null ? $"Whenever {def.Name} {string.Join(" or ", t.AllEvents().Select(VerbOf))}" : t.Event switch
        {
            TriggerEvent.EntersBattlefield => $"When {def.Name} enters the battlefield",
            TriggerEvent.Dies => $"When {def.Name} dies",
            TriggerEvent.LeavesBattlefield => $"When {def.Name} leaves the battlefield",
            TriggerEvent.Attacks => $"Whenever {def.Name} attacks",
            TriggerEvent.DealsDamage => $"Whenever {def.Name} deals damage",
            TriggerEvent.Upkeep => "At the beginning of your upkeep",
            TriggerEvent.EndStep => "At the beginning of your end step",
            TriggerEvent.Draw => "Whenever you draw a card",
            TriggerEvent.FirstMainPhase => "At the beginning of your first main phase", // G1: 505.1
            TriggerEvent.Blocks => $"Whenever {def.Name} blocks",                 // 0.3.26
            TriggerEvent.BecomesBlocked => $"Whenever {def.Name} becomes blocked", // 0.3.26
            TriggerEvent.IsDealtDamage => $"Whenever {def.Name} is dealt damage",  // 0.3.26
            TriggerEvent.RollsDice => t.Scope == "each" ? "Whenever a player rolls one or more dice" : "Whenever you roll one or more dice", // 0.3.30 (706)
            _ => $"When {def.Name} triggers",
        };
        if (t.Source != null && t.Event != TriggerEvent.FirstMainPhase) when = WatcherWhen(t); // E1 (G1: a step trigger's source is "you")
        if (t.Partner != null) when += " by a creature" + (t.Partner.Keywords.IsDefaultOrEmpty ? "" : " with " + string.Join(" and ", t.Partner.Keywords.Select(k => k.Replace('_', ' ')))); // 0.3.36 (INT-23)
        if (t.IfControls != null) when += $", if you control {Article(t.IfControls)} {t.IfControls}";
        if (t.RequiresCommander) when += ", if you control your commander";
        string what = t.Effect switch
        {
            CardEffect.DrawCards => $"draw {(t.EffectValue == 1 ? "a card" : NumberWord(t.EffectValue) + " cards")}",
            CardEffect.GainLife => t.EffectValue == 1 ? "you gain 1 life" : $"you gain {NumberWord(t.EffectValue)} life",
            CardEffect.DamageAny => $"deal {NumberWord(t.EffectValue)} damage to {(t.TargetPlayer == "self" ? "itself" : PlayerSetPhrase(t.TargetPlayer))}", // 0.3.30: "itself"
            CardEffect.RollDice when t.Pump is { } re => re.Value == 1 ? $"roll a d{re.Sides}" : $"roll {NumberWord(re.Value)} d{re.Sides}", // 0.3.30 (706.1)
            CardEffect.AddMana when t.ManaColor is { } mc => "add " + string.Concat(Enumerable.Repeat("{" + ManaSymbol(mc) + "}", Math.Max(1, t.EffectValue))), // G1
            CardEffect.LoseLife => t.TargetPlayer switch
            {
                "eachOpponent" => t.EffectValue == 1 ? "each opponent loses 1 life" : $"each opponent loses {NumberWord(t.EffectValue)} life",
                "eachPlayer" => t.EffectValue == 1 ? "each player loses 1 life" : $"each player loses {NumberWord(t.EffectValue)} life",
                _ => t.EffectValue == 1 ? "you lose 1 life" : $"you lose {NumberWord(t.EffectValue)} life",
            },
            CardEffect.CreateToken when t.TokenId != null => t.EffectValue == 1 ? "create a token (described below)" : $"create {t.EffectValue} tokens (described below)", // 0.3.27
            CardEffect.Sacrifice => "sacrifice it", // 0.3.27 (701.21a)
            CardEffect.Attach when t.TargetSpec != null => $"attach target {TargetNoun(t.TargetSpec)} to it", // 0.3.28 (603.3d)
            CardEffect.AttachSourceTo when t.TargetSpec != null => $"attach it to target {TargetNoun(t.TargetSpec)}"
                + (t.Pump is { Word: "chosenTarget" } cg ? $". That creature gains {AndList((cg.Keywords ?? ImmutableArray.Create(cg.Keyword ?? "")).Select(KeywordPhrase).ToList())}"
                    + (cg.Duration == "indefinite" ? "" : " until end of turn") : ""), // 0.3.35 (301.5b); 0.3.36 attach-then-grant
            CardEffect.DestroyTargetCreature when t.Pump is { Word: "triggerObject" } => "destroy that creature", // 0.3.36
            CardEffect.GrantKeyword when t.Pump is { Word: "triggerObject" } tg => $"that creature gains {AndList((tg.Keywords ?? ImmutableArray.Create(tg.Keyword ?? "")).Select(KeywordPhrase).ToList())}"
                + (tg.Duration == "indefinite" ? "" : " until end of turn"), // 0.3.36
            CardEffect.Pump when t.Pump is { Word: "group", GroupSelector: { } gs } gp => $"{GroupNoun(gs)} get {(gp.Power >= 0 ? "+" : "")}{gp.Power}/{(gp.Toughness >= 0 ? "+" : "")}{gp.Toughness}"
                + (gp.Duration == "indefinite" ? "" : " until end of turn"), // 0.3.36 (611.2c)
            CardEffect.Pump when t.Pump is { } pe => $"it gets {(pe.Power >= 0 ? "+" : "")}{pe.Power}/{(pe.Toughness >= 0 ? "+" : "")}{pe.Toughness}"
                + (pe.Duration == "indefinite" ? "" : " until end of turn"), // 0.3.26 (bushido 702.45a)
            _ => t.Effect.ToString(),
        };
        if (t.Optional) what = "you may " + (what.StartsWith("you ", StringComparison.Ordinal) ? what[4..] : what); // 0.3.29 (603.5)
        if (t.DelayedUntilStep.HasValue)
            return $"{when}, {what} at the beginning of the next end step.";
        return $"{when}, {what}.";
    }

    private static string SpellSentence(CardDefinition def, CardDatabase? db) => def.Effect switch
    {
        CardEffect.DrawCards => def.EffectValue == 1 ? "Draw a card." : $"Draw {NumberWord(def.EffectValue)} cards.",
        CardEffect.DestroyTargetCreature => "Destroy target creature.",
        CardEffect.DestroyAll => "Destroy all creatures.",
        CardEffect.CounterTargetSpell => "Counter target spell.",
        CardEffect.GainLife => def.EffectValue == 1 ? "You gain 1 life." : $"You gain {NumberWord(def.EffectValue)} life.",
        CardEffect.DamageAny when def.TargetsRequired > 0 => def.TargetType switch
        {
            "any" => $"Deal {NumberWord(def.EffectValue)} damage to any target.",
            "player" => $"Deal {NumberWord(def.EffectValue)} damage to target player.",
            "opponent" => $"Deal {NumberWord(def.EffectValue)} damage to target opponent.",
            _ => $"Deal {NumberWord(def.EffectValue)} damage to target creature.",
        },
        CardEffect.DamageAny when def.EffectTargetPlayer == DslVocabulary.EachCreatureOpponentsControl // G1: Easy Pickings
            => $"Deal {NumberWord(def.EffectValue)} damage to each creature your opponents control.",
        CardEffect.DamageAny => $"Deal {NumberWord(def.EffectValue)} damage to {PlayerSetPhrase(def.EffectTargetPlayer)}.",
        CardEffect.GrantKeyword when def.GrantedKeywords is { Count: > 0 } gk // G1: Concerted Care
            => $"Target artifact or creature you control gains {AndList(gk.Select(k => k.Replace('_', ' ')).ToList())} until end of turn.",
        CardEffect.LoseLife when def.TargetsRequired > 0 => def.TargetType switch
        {
            "player" => def.EffectValue == 1 ? "Target player loses 1 life." : $"Target player loses {NumberWord(def.EffectValue)} life.",
            _ => def.EffectValue == 1 ? "Target opponent loses 1 life." : $"Target opponent loses {NumberWord(def.EffectValue)} life.",
        },
        CardEffect.LoseLife => def.EffectTargetPlayer switch
        {
            "eachOpponent" => def.EffectValue == 1 ? "Each opponent loses 1 life." : $"Each opponent loses {NumberWord(def.EffectValue)} life.",
            "eachPlayer" => def.EffectValue == 1 ? "Each player loses 1 life." : $"Each player loses {NumberWord(def.EffectValue)} life.",
            _ => def.EffectValue == 1 ? "You lose 1 life." : $"You lose {NumberWord(def.EffectValue)} life.",
        },
        CardEffect.CreateToken when db != null && def.TokenId != null && db.TryGet(def.TokenId, out var tok) && tok != null
            => TokenSentence(def, tok),
        CardEffect.CreateToken => "Create creature tokens.",
        CardEffect.AddCounters => def.EffectValue == 1
            ? "Put a +1/+1 counter on target creature."
            : $"Put {NumberWord(def.EffectValue)} +1/+1 counters on target creature.",
        CardEffect.MoveZoneTo => (def.MoveDestination, def.MoveToLibraryTop) switch
        {
            (Zone.Hand, _) => "Return target creature to its owner's hand.",
            (Zone.Graveyard, _) => "Put target creature into its owner's graveyard.",
            (Zone.Exile, _) => "Exile target creature.",
            (Zone.Library, true) => "Put target creature on top of its owner's library.",
            (Zone.Library, false) => "Put target creature on the bottom of its owner's library.",
            (Zone.Battlefield, _) => "Put target creature onto the battlefield.",
            _ => "Move target creature.",
        },
        CardEffect.CopyPermanent when !def.IsCreature => "Create a token that's a copy of target creature"
            + (def.CopyExceptKeywords is { Count: > 0 }
                ? $", except it doesn't have {string.Join(", ", def.CopyExceptKeywords)}" : "")
            + (def.CopyExceptTypes is { Count: > 0 }
                ? $", except it isn't {string.Join(" or ", def.CopyExceptTypes)}" : "")
            + (def.CopyPlusCounters > 0 ? $", with {NumberWord(def.CopyPlusCounters)} +1/+1 counters on it" : "")
            + ".",
        CardEffect.CopyPermanent => "You may have this creature enter as a copy of target creature"
            + (def.CopyExceptKeywords is { Count: > 0 }
                ? $", except it doesn't have {string.Join(", ", def.CopyExceptKeywords)}" : "")
            + (def.CopyExceptTypes is { Count: > 0 }
                ? $", except it isn't {string.Join(" or ", def.CopyExceptTypes)}" : "")
            + (def.CopyPlusCounters > 0 ? $", with {NumberWord(def.CopyPlusCounters)} +1/+1 counters on it" : "")
            + ".",
        CardEffect.CopySpell when def.CopyNewTargets == "choose" => "Copy target spell. You may choose new targets for the copy. The copy isn't cast.",
        CardEffect.CopySpell => "Copy target spell with the same targets. The copy isn't cast.",
        CardEffect.None when def.Replacements is { Count: > 0 } => "", // pure shield spell: the ability sentences above are the rules text
        _ => $"{def.Effect}.",
    };

    private static string PlayerSetPhrase(string? sel) => sel switch
    {
        "eachOpponent" => "each opponent",
        "eachPlayer" => "each player",
        _ => "you",
    };

    private static string TokenSentence(CardDefinition def, CardDefinition tok)
    {
        // Token TypeLine is loader-generated ("Creature — Soldier Scout"): subtypes ride after the em dash.
        string sub = tok.TypeLine.Contains('—') ? tok.TypeLine.Split('—')[1].Trim() : "";
        string kind = (sub.Length > 0 ? sub + " " : "") + "creature";
        string count = def.EffectValue == 1 ? "a" : NumberWord(def.EffectValue);
        string plural = def.EffectValue == 1 ? "token" : "tokens";
        string kw = tok.Keywords is { Count: > 0 } ? " with " + string.Join(", ", tok.Keywords) : "";
        return $"Create {count} {tok.Power}/{tok.Toughness} {kind} {plural}{kw}.";
    }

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
        return "aeiou".Contains(c) ? "an" : "a";
    }

    /// <summary>0.3.25: the value a computed amount is described with ("X"; the sentence then says what X is).</summary>
    private const int X = int.MinValue;

    internal static string NumberWord(int n) => n switch
    {
        X => "X",
        0 => "zero", 1 => "one", 2 => "two", 3 => "three", 4 => "four",
        5 => "five", 6 => "six", 7 => "seven", 8 => "eight", 9 => "nine",
        10 => "ten", 11 => "eleven", 12 => "twelve",
        _ => n.ToString(),
    };
}
