// Hideaway N (702.75a) and "you may play the exiled card without paying its mana cost if [creatures you control] have total power N or greater" (0.3.76, schema v0.46, DECISIONS D110; ruling
// ENGINE-2026-12-25-hidden-cards, rows 1, 3 and 4): Mosswort Bridge. Who may see a face-down card in exile is on its ExileLink.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>The two listed shapes (manifest `abilityShapes`), judged and lowered whole.</summary>
internal static class Hideaway
{
    internal const string Since = DslVocabulary.Batch14Since, ShapeName = "hideaway", PlayShape = "playExiledIfTotalPower", PlayNode = "playExiled";
    private const string YourCreatures = "{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}";
    internal static IEnumerable<AbilityShapes.Shape> Shapes()
    {
        static JsonElement E(string s) => JsonDocument.Parse(s).RootElement.Clone();
        yield return new(ShapeName, "triggered", Since, E("[{\"node\":\"lookTop\",\"count\":\"$n\",\"take\":{\"exactly\":1},\"destination\":\"exile\",\"faceDown\":true,\"rest\":\"bottomRandom\"}]"));
        yield return new(PlayShape, "activated", Since, E("[{\"node\":\"" + PlayNode + "\",\"optional\":true,\"if\":{\"condition\":\"compare\",\"left\":{\"kind\":\"total\",\"stat\":\"power\",\"of\":" + YourCreatures + "},\"op\":\"atLeast\",\"right\":\"$n\"}}]"));
    }
    internal static ImmutableArray<AbilityEffect>? Lower(string name, JsonElement ef) => name switch
    {
        ShapeName => ImmutableArray.Create(new AbilityEffect(CardEffect.LookTop, ef[0].GetProperty("count").GetInt32(), 0, "", "you", null, "bottomRandom", GroupSelector: "{\"of\":\"card\"}", Destination: Zone.Exile)),
        PlayShape => ImmutableArray.Create(new AbilityEffect(CardEffect.PlayExiled, ef[0].GetProperty("if").GetProperty("right").GetInt32(), 0, "", "you", null, "you")), // its own question has "none", so it isn't Optional
        _ => null,
    };
    /// <summary>A look that hides the card it takes: exactly one, exiled face down, not revealed.</summary>
    internal static bool Hides(AbilityEffect e) => e is { Effect: CardEffect.LookTop, Destination: Zone.Exile };
    internal static string? Text(AbilityEffect e) => Hides(e) ? $"look at the top {(e.Value == 1 ? "card" : e.Value + " cards")} of your library, exile one face down, then put the rest on the bottom in a random order"
        : e.Effect == CardEffect.PlayExiled ? $"you may play the exiled card without paying its mana cost if creatures you control have total power {e.Value} or greater" : null;
    /// <summary>The printed keyword for the trigger that hideaway is (702.75a), or null.</summary>
    internal static string? Keyword(TriggerDef t) => t is { Event: TriggerEvent.EntersBattlefield, Source: null, Pump.List: { } l } && l.Count() == 1 && Hides(l.First()) ? $"Hideaway {l.First().Value}" : null;

    [Flags] internal enum Ablation { None = 0, EveryoneSees = 1, CountedEarly = 2, FreeLand = 4 }
    /// <summary>TEST-ONLY ablations (HideawayTests): everybody sees the hidden card; the power is not counted as the ability resolves; a land from under it is free of the land limit.</summary>
    internal static Ablation TestAblation { get; set; }
    internal static bool Off(Ablation a) => (TestAblation & a) != 0;
}

/// <summary>After the hidden card's move (400.7j): the link that says who may look at it, then the rest of the look.</summary>
internal sealed record HideTail(AbilityRun Run, ImmutableArray<int> Taken, ReplacementTail Next) : ReplacementTail;
/// <summary>607.3: after one exiled card was played: the others this permanent exiled, if there are any. A player who takes none is asked nothing more (AfterFreeCast).</summary>
internal sealed record PlayExiledTail(AbilityRun Run, AbilityEffect Effect, ReplacementTail Next) : ReplacementTail;

public sealed partial class GameEngine
{
    // ------------------------------------------------------------------ who may see it (406.3)
    /// <summary>The link of a card that is face down in exile, or null.</summary>
    private ExileLink? HiddenLink(int id) => HiddenLink(State, id);
    private static ExileLink? HiddenLink(GameState s, int id) // no lambda: a preview asks it for every object
    {
        if (s.ExileLinks is not { } links) return null;
        foreach (var l in links) if (l.FaceDown && l.ExiledIds.Contains(id)) return l;
        return null;
    }
    private static bool MayLook(ExileLink l, int seat) => (l.Lookers >> seat & 1) != 0 || Hideaway.Off(Hideaway.Ablation.EveryoneSees);

    /// <summary>406.3 (Wizards 2022-04-29): whoever has controlled the permanent since may look too. Who controls it is derived (I23), so the main loop looks before anybody gets priority, and only while such a link exists.</summary>
    private void AddHiddenCardLookers()
    {
        if (State.ExileLinks is not { } links) return;
        foreach (var l in links)
            if (l.FaceDown && State.Objects.TryGetValue(l.SourceObjectId, out var s) && s.Zone == Zone.Battlefield && Ctl(s) is int c && (l.Lookers >> c & 1) == 0) Append(new ExileLookerAddedEvent(0, l.LinkId, c));
    }

    // ------------------------------------------------------------------ hideaway (702.75a)
    private bool RunHide(HideTail t)
    {
        var ids = ExiledFrom(t.Taken);
        if (!ids.IsEmpty) Append(new ExileLinkCreatedEvent(0, t.Run.SourceId, t.Run.Controller, ids, "owner", "702.75a") { FaceDown = true, Lookers = 1 << t.Run.Controller });
        return RunTail(t.Next, null);
    }

    // ------------------------------------------------------------------ playing it (608.2g)
    /// <summary>The cards the source exiled that are still there: also when the source is gone (607.2a, 113.7a).</summary>
    private IEnumerable<int> HiddenBy(int sourceId) => (State.ExileLinks ?? ImmutableList<ExileLink>.Empty).Where(l => l.FaceDown && l.SourceObjectId == sourceId).SelectMany(l => l.ExiledIds);

    /// <summary>The power is counted once, now (608.2h), then the question.</summary>
    private bool RunPlayExiled(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        if (!AliveCheck(run.Controller)) return RunTail(next, null);
        if (IsSandbox) { _preview!.Flag("LeftOutHidden", $"a card played by {Cards.Get(run.DefId).Name} was left out"); return RunTail(next, null); } // I24
        int power = Amounts.Evaluate(new ComputedAmount("total", EffectHooks.ParseSelectorCached("{\"of\":\"permanent\",\"controller\":\"you\",\"types\":[\"Creature\"]}"), Stat: "power"),
            new AmountContext(run.Controller, run.SourceId, null, null, _ => null), State, Cards);
        return power < e.Value && !Hideaway.Off(Hideaway.Ablation.CountedEarly) ? RunTail(next, null) : AskFreeCast(new PendingEffectChoice(run, e, new PlayExiledTail(run, e, next), run.Controller));
    }

    /// <summary>305.2b, 305.3: a land only on the player's own turn, with a land play left.</summary>
    private bool LandPlayableNow(int player) => player == State.ActivePlayer && HasLandPlayLeft(State.Players[player]) || Hideaway.Off(Hideaway.Ablation.FreeLand);
}
