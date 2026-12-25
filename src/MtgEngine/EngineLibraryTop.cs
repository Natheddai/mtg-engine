// "You may look at the top card of your library any time" and "you may cast [filter] spells from the top of your library" (0.3.76, schema v0.46, DECISIONS D110; ruling
// ENGINE-2026-12-25-hidden-cards, rows 1 and 2): Mystic Forge.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>The two statics, judged by the loader and the checker (401.5, 601.3). `seeTopCard` has one form (WholeStatics); `castFromTop` takes `spells` as castAsThoughFlash does.</summary>
internal static class LibraryTop
{
    internal const string See = "seeTopCard", Cast = "castFromTop", Since = DslVocabulary.Batch14Since;
    internal static readonly string[] Without = { "affected", "while", "zone" };
    internal static string CastRefused => $"{Cast}: `spells` (of: spell) cast from the top of `you`r library, for as long as its source remains, without affected, while or zone, only";
    internal static RuleStaticDef? CastOf(JsonElement a)
    {
        string Str(string f) => a.TryGetProperty(f, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()! : "";
        return Str("players") == "you" && Str("duration") == "whileSourceRemains" && !Without.Append("target").Append("whileV06").Any(f => a.TryGetProperty(f, out _))
            && a.TryGetProperty("spells", out var s) && s.ValueKind == JsonValueKind.Object && Selectors.Parse(s).Of == "spell" ? new RuleStaticDef(Cast, null, "you", Spells: s.GetRawText()) : null;
    }

    // ------------------------------------------------------------------ one sentence that means nothing without another
    /// <summary>What a card must say somewhere for another of its abilities to do anything here (manifest `v06.cardNeeds`): a cast from the top needs the look, "the exiled card" needs what exiled it.
    /// A file with one and not the other has lost a sentence, or says it in a way that isn't built ("play with the top card of your library revealed").</summary>
    internal static object Manifest => new Dictionary<string, object> { ["since"] = Since, ["needs"] = new[]
    {
        new Dictionary<string, object> { ["static"] = Cast, ["withStatic"] = See },
        new Dictionary<string, object> { ["shape"] = Hideaway.PlayShape, ["withShape"] = Hideaway.ShapeName },
    } };
    internal static string? Missing(JsonElement card)
    {
        if (card.ValueKind != JsonValueKind.Object || !card.TryGetProperty("abilities", out var abs) || abs.ValueKind != JsonValueKind.Array) return null;
        bool cast = false, see = false, play = false, hide = false;
        foreach (var a in abs.EnumerateArray())
        {
            if (a.ValueKind != JsonValueKind.Object) continue;
            if (a.TryGetProperty("static", out var s) && s.ValueKind == JsonValueKind.String) { cast |= s.GetString() == Cast; see |= s.GetString() == See; }
            if (!a.TryGetProperty("effects", out var ef)) continue;
            play |= AbilityShapes.Of("activated", ef)?.Name == Hideaway.PlayShape; hide |= AbilityShapes.Of("triggered", ef)?.Name == Hideaway.ShapeName;
        }
        return cast && !see ? $"{Cast} on a card without {See} not implemented (401.5)" : play && !hide ? "\"the exiled card\" on a card without hideaway not implemented (607.2a)" : null;
    }
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (LibraryTopTests): everybody sees the top card; every card may be cast from it; the next card shows while a payment is unfinished.</summary>
    [Flags] internal enum LibraryTopAblation { None = 0, EveryoneSees = 1, AnyCard = 2, ShownWhilePaying = 4 }
    internal static LibraryTopAblation TestLibraryTopAblation { get; set; }

    /// <summary>401.5: a spell or an ability is being paid for, so a new top card isn't shown yet: from the start of the payment (PayWithSources) until it is made or taken back. Not state: it is only read
    /// while a payment waits on a question.</summary>
    private bool _paying;

    private bool HasRule(int player, Func<RuleStaticDef, bool> rule)
    {
        foreach (var id in State.Battlefield)
            if (State.Objects.TryGetValue(id, out var o) && Ctl(o, StoredCtl.Conditions) == player && EffectHooks.EffectiveRuleStatics(o, State, Cards).Any(rule)) return true;
        return false;
    }

    /// <summary>401.5: the top card of this player's own library, if a permanent they control lets them look at it, at any time; null otherwise.</summary>
    private int? TopSeenBy(int player)
    {
        if (!Cards.AnySeeTop || player < 0 || player >= State.Players.Length || State.Players[player] is not { IsAlive: true, Library: { IsEmpty: false } lib }) return null;
        return _paying && (TestLibraryTopAblation & LibraryTopAblation.ShownWhilePaying) == 0 || !State.Objects.ContainsKey(lib[0]) || !HasRule(player, rs => rs.Node == LibraryTop.See) ? null : lib[0];
    }

    /// <summary>Whether this seat sees that card because it is the top card of its library.</summary>
    private bool SeesAsTop(int seat, int id)
        => Cards.AnySeeTop && (TopSeenBy(seat) == id || (TestLibraryTopAblation & LibraryTopAblation.EveryoneSees) != 0 && State.Players.Any(p => TopSeenBy(p.Index) == id));

    /// <summary>601.3: what the player may cast of the top card of their library now: the card, and its Adventure, each by its own characteristics (716.3a); never a land. Asked when the cast begins, not
    /// again: a permission used up while paying was there (601.3).</summary>
    private (bool Spell, bool Adventure) CastableFromTop(int player, int cardId)
    {
        if (TopSeenBy(player) != cardId || !State.Objects.TryGetValue(cardId, out var o) || !Cards.TryGet(o.DefinitionId, out var def) || def == null) return default;
        bool May(CardDefinition d) => !d.IsLand && ((TestLibraryTopAblation & LibraryTopAblation.AnyCard) != 0 || HasRule(player, rs => rs.Node == LibraryTop.Cast && SpellMatches(rs.Spells!, d, player)));
        return (May(def), def.AdventureId is { } a && Cards.TryGet(a, out var adv) && adv != null && May(adv));
    }
}
