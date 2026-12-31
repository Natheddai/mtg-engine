using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>PlayerApi 1.37.0 (D121): one choice every player may know, in the order they were made: who, for which card, and what. Kind: mode (700.2; Chosen is its text) | color (a letter) |
/// creatureType | word (one of the words the card offers) | riot | number ({X}, or an amount paid as something resolves) | player (the opponent promised a gift) | mana (the mana a
/// choice of colour made, "{R}{R}") | dice (what was rolled; no choice, but public the same way). Text: the whole as a sentence. ObjectId: the card's object then, when it is known;
/// DefinitionId is "" and Card "a card" when an older log doesn't say.</summary>
public sealed record PublicChoice(int Seq, int Player, string Card, string DefinitionId, int? ObjectId, string Kind, string Chosen, string Text);

/// <summary>1.37.0 (D121; 608.2d, 611.2c): an effect that is still going on and depends on a colour or creature type chosen as it was made: its card, who controls it, what was chosen, and
/// the permanents it applies to (none: it is about damage, or about players). It leaves the view when the effect ends.</summary>
public sealed record ChosenEffectView(string Card, string DefinitionId, int Controller, string Kind, string Chosen, ImmutableArray<int> Affected, string Until, string Text);

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (PublicChoiceTests): effects forget what was chosen; every answered request is told, hidden ones too.</summary>
    [Flags] internal enum PublicChoiceAblation { None = 0, EffectForgets = 1, TellsHidden = 2 }
    internal static PublicChoiceAblation TestPublicChoiceAblation { get; set; }

    /// <summary>The public choices whose Seq is above <paramref name="after"/>. Read from the log (I8), so a rebuilt game tells the same. Only the kinds named here are told: a search, a
    /// look at a library, a scry, a discard or an order of cards never is.</summary>
    internal ImmutableArray<PublicChoice> PublicChoicesAfter(int after)
    {
        var res = ImmutableArray.CreateBuilder<PublicChoice>();
        int from = Math.Clamp(after + 1, 0, _log.Count);
        while (from > 0 && _log[from - 1] is not DecisionLoggedEvent) from--; // a stretch begins after an answer
        for (int k = from; k < _log.Count;)
        {
            int end = k;
            while (end < _log.Count && _log[end] is not DecisionLoggedEvent) end++;
            // An answer is logged after what it led to, so it is told first; its Seq is that of the first of them.
            if (end < _log.Count && _log[end] is DecisionLoggedEvent d && _log[k].Seq > after && ChoiceOf(d, _log[k].Seq) is { } answered) res.Add(answered);
            for (; k < end; k++) if (_log[k].Seq > after) res.AddRange(ChoicesIn(_log[k]));
            k = end + 1;
        }
        return res.ToImmutable();
    }

    /// <summary>TEST-ONLY: an event written into a fork's log, to read it back; the state isn't touched.</summary>
    internal void TestLog(GameEvent e) => _log.Add(e);

    private PublicChoice Told(int seq, int player, string defId, int? obj, string kind, string chosen, string verb)
    {
        string card = defId.Length > 0 ? DefName(defId) : "a card";
        return new PublicChoice(seq, player, card, defId, obj, kind, chosen, $"{State.Players[player].Name} {verb} for {card}.");
    }

    /// <summary>What an object was as it came to be, from the log: its owner has left the game, so it is gone without a move (800.4a). Only for a permanent or a spell, which everyone saw.</summary>
    private string MadeAs(int id)
    {
        for (int k = _log.Count - 1; k >= 0; k--)
            if (_log[k] is ObjectMovedZoneEvent { NewObject: { Zone: Zone.Battlefield or Zone.Stack } o } && o.Id == id) return o.DefinitionId;
            else if (_log[k] is TokenCreatedEvent { Token: var t } && t.Id == id) return t.DefinitionId;
        return "";
    }

    /// <summary>What an answered request told everyone, or null: it is part of a cast or an activation that may still be taken back (told when it is made, <see cref="ChoicesIn"/>), it is
    /// seen on the battlefield anyway, or it is hidden.</summary>
    private PublicChoice? ChoiceOf(DecisionLoggedEvent d, int seq)
    {
        string DefOf(int id) => State.Objects.TryGetValue(id, out var o) ? o.DefinitionId : LastKnownFromLog(id)?.DefinitionId ?? MadeAs(id);
        PublicChoice Word(string def, int? obj, string kind, string c) => Told(seq, d.Request.PlayerIndex, def, obj, kind, c, $"chose {(kind == "color" ? Describe.ColorName(c) : c)}");
        PublicChoice Mana(int src, IEnumerable<ManaColor> colors) { string made = string.Concat(colors.Select(Describe.ManaText)); return Told(seq, d.Request.PlayerIndex, DefOf(src), src, "mana", made, $"chose {made}"); }
        return (d.Request, d.Response) switch
        {
            (ChooseWordRequest q, ChooseWordResponse a) => Word(q.DefinitionId ?? "", null, q.WordKind, a.Choice),
            (EntryChoiceRequest { EntryKind: "creatureType" or "color" or "word" or Riot.Node } q, EntryChoiceResponse a) => Word(q.DefinitionId, null, q.EntryKind, a.Choice),
            (ChooseXRequest { SourceStackId: not null } q, ChooseXResponse a) => Told(seq, q.PlayerIndex, DefOf(q.SourceObjectId), q.SourceObjectId, "number", $"{a.X}", $"chose X = {a.X}"),
            (ManaChoiceRequest q, ManaChoiceResponse a) => Mana(q.SourceObjectId, q.Combinations is { } sets ? sets[a.OptionIndex] : Enumerable.Repeat(q.Options[a.OptionIndex], Math.Max(1, q.Amount))),
            (ChooseManaMixRequest q, ChooseManaMixResponse a) => Mana(q.SourceObjectId, a.Mana.SelectMany(m => Enumerable.Repeat(m.Color, m.Count))),
            _ => (TestPublicChoiceAblation & PublicChoiceAblation.TellsHidden) != 0 && d.Request is SearchLibraryRequest or LibraryLookRequest or ScryRequest or DiscardRequest
                ? Told(seq, d.Request.PlayerIndex, "", null, d.Request.Kind, d.Response.ToString(), "chose something") : null,
        };
    }

    /// <summary>What one event told everyone: the choices a spell or ability was put on the stack with (601.2b, 602.2b), and a roll (706).</summary>
    private IEnumerable<PublicChoice> ChoicesIn(GameEvent e)
    {
        switch (e)
        {
            case SpellCastEvent { Choices: { } c } s: return CastChoicesOf(s.Seq, s.Controller, s.DefinitionId, s.StackObjectId, c, -1);
            case AbilityActivatedEvent { Item.Choices: { } c } a: return CastChoicesOf(a.Seq, a.Item.ControllerIndex, a.Item.DefinitionId, a.Item.SourceObjectId, c, a.Item.AbilityIndex);
            case ManaAbilityActivatedEvent { X: int x } m:
                string def = State.Objects.TryGetValue(m.SourceObjectId, out var src) ? src.DefinitionId : LastKnownFromLog(m.SourceObjectId)?.DefinitionId ?? MadeAs(m.SourceObjectId);
                return new[] { Told(m.Seq, m.Player, def, m.SourceObjectId, "number", $"{x}", $"chose X = {x}") };
            case DiceRolledEvent r:
                string rolled = string.Join(", ", r.Results), more = r.Added is int plus ? $" {(plus < 0 ? "-" : "+")} {Math.Abs((long)plus)}" : "";
                return new[] { Told(r.Seq, r.PlayerIndex, r.DefinitionId ?? "", r.SourceObjectId, "dice", rolled + more,
                    $"rolled {rolled}{more} on {(r.Results.Length == 1 ? "a" : r.Results.Length)} d{r.Sides}{(r.Ignored is { } gone ? $" (ignored: {string.Join(", ", gone)})" : "")}") };
            default: return Array.Empty<PublicChoice>();
        }
    }

    private IEnumerable<PublicChoice> CastChoicesOf(int seq, int player, string defId, int obj, CastChoices c, int ability)
    {
        if (c.Modes is { } modes && Cards.TryGet(defId, out var def) && def != null && (ability < 0 ? def.Modal : def.Activated?.FirstOrDefault(a => a.Index == ability)?.Modal) is { } modal)
            foreach (int m in modes)
            {
                string text = Describe.ModeText(def, modal.Modes[m], Cards);
                yield return Told(seq, player, defId, obj, "mode", text, "chose a mode") with { Text = $"{State.Players[player].Name} chose for {def.Name}: {text}" };
            }
        if (c.X is int x) yield return Told(seq, player, defId, obj, "number", $"{x}", $"chose X = {x}");
        if (c.GiftTo is int to) yield return Told(seq, player, defId, obj, "player", State.Players[to].Name, $"promised {State.Players[to].Name} the gift");
    }

    // ------------------------------------------------------------------ effects that depend on one
    private ImmutableArray<ChosenEffectView>? ChosenEffects()
    {
        List<ChosenEffectView>? res = null;
        foreach (var e in State.ContinuousEffects)
            if (e.Chosen is { } c)
            {
                var on = (e.AffectedIds ?? ImmutableArray<int>.Empty).Where(id => State.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield).ToImmutableArray();
                if (on.IsEmpty && e.AffectedIds is { IsDefaultOrEmpty: false }) continue; // they are all gone (400.7)
                Add(e.SourceDefId, e.ChosenBy, c, on, e.Duration);
            }
        foreach (var e in State.ReplacementEffects) if (e.SourceColor is { } c) Add(e.SourceDefId, e.ControllerIndex, c, ImmutableArray<int>.Empty, e.Duration);
        return res?.ToImmutableArray();
        void Add(string def, int by, string chosen, ImmutableArray<int> on, string until)
        {
            string kind = Describe.IsColorLetter(chosen) ? "color" : "creatureType", said = kind == "color" ? Describe.ColorName(chosen) : chosen;
            res ??= new List<ChosenEffectView>();
            int same = res.FindIndex(x => x.DefinitionId == def && x.Controller == by && x.Chosen == chosen && x.Until == until && x.Affected.SequenceEqual(on)); // "gains A and B" is two entries
            if (same < 0) res.Add(new ChosenEffectView(DefName(def), def, by, kind, chosen, on, until, $"{DefName(def)}: {said} was chosen."));
        }
    }
}
