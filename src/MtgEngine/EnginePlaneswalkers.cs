// Planeswalkers, the rule (0.3.73, schema v0.46, DECISIONS D107; ruling ENGINE-2026-12-24-planeswalkers, slice 1): loyalty (306), loyalty abilities (606), damage to them
// (120.3c, 306.8), 0 loyalty (704.5i), attacking them (508.1b, 508.5, 510.1b, 702.19f) and leaving combat (506.4).
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MtgEngine;

/// <summary>1.28.0 (D107; 508.1b): a planeswalker an attacking creature may be declared as attacking. Defender: the opponent who controls it, the DefenderPlayerIndex of such an
/// attack; Cost: what one creature attacking it adds to the attack's cost (508.1h), null when nothing.</summary>
public sealed record AttackablePlaneswalker(int ObjectId, int Defender, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ManaCost? Cost = null)
{
    /// <summary>1.29.0 (D108; 508.1c): "no more than N creatures can attack" it: the most attacks one declaration may name it in; null: any number. More are refused.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? MaxAttackers { get; init; }
}

/// <summary>1.28.0 (D107): what a previewed combat does to one planeswalker. LoyaltyAfter: 0 when it is gone.</summary>
public sealed record PlaneswalkerOutcome(int ObjectId, string DefinitionId, int Controller, int LoyaltyBefore, int LoyaltyAfter, int DamageTaken, bool Dies);

/// <summary>What the loader, the checker and the rules share about planeswalkers (manifest `v06.planeswalkers`).</summary>
internal static class Planeswalkers
{
    internal const string Type = "Planeswalker", Since = DslVocabulary.Batch14Since, Counter = "loyalty", CostKind = "loyalty", Field = "loyalty", Covers = "youOrPlaneswalkers";

    /// <summary>TEST-ONLY ablations (PlaneswalkerTests), each shown failing. PlayerHit: the damage of an attack on a planeswalker is dealt to its controller; Marked: damage is marked
    /// on it and no loyalty is lost; PerAbility: "once a turn" is counted for each ability; YouCoversThem: "can't attack you unless" costs for an attack on a planeswalker too;
    /// StaysInCombat: a change of controller leaves a permanent in combat; YourShields: a shield for "you" covers your planeswalkers. D108: LimitIgnored: any number of creatures
    /// can attack The Eternal Wanderer; SorceryOnly: no loyalty ability at instant speed; ReturnAtControllers: her exiled card comes back at her controller's end step.</summary>
    [Flags] internal enum Ablation { None = 0, PlayerHit = 1, Marked = 2, PerAbility = 4, YouCoversThem = 8, StaysInCombat = 16, YourShields = 32, LimitIgnored = 64, SorceryOnly = 128, ReturnAtControllers = 256 }
    internal static Ablation Test { get; set; }
    internal static bool Off(Ablation a) => (Test & a) != 0;

    /// <summary>Whether a card type loads in a file of this MINOR.</summary>
    internal static bool IsCardType(string type, int minor, StringComparer cmp) => DslVocabulary.CardTypeNames.Contains(type, cmp) || minor >= DslVocabulary.MinorOf(Since) && cmp.Equals(type, Type);
    internal static bool IsOne(JsonElement card) => card.ValueKind == JsonValueKind.Object && card.TryGetProperty("types", out var t) && t.ValueKind == JsonValueKind.Array && t.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && x.GetString() == Type);

    internal const string FaceRefused = "a planeswalker as a face of a double-faced card not implemented", LoyaltyRefused = "a planeswalker needs 'loyalty', a whole number of at least 1 (306.5a; X and counted numbers not implemented)",
        LoyaltyNotIts = "'loyalty' belongs to a planeswalker (306.5)", CostNotIts = "a loyalty cost belongs to a planeswalker's own activated ability (606.2)",
        CostRefused = "a loyalty cost is its ability's only cost, and implies when and how often it is activated (606.3): no other cost, timing, limit, zone or costModifier";
    private static readonly string[] NotWithCost = { "costModifier", "limit", "timing", "zone" };

    /// <summary>Why this card is refused as a planeswalker, or for a loyalty cost, or null (from the version that has them).</summary>
    internal static string? Refusal(JsonElement card)
    {
        bool one = IsOne(card), has = card.TryGetProperty(Field, out var l);
        if (one && !(has && l.ValueKind == JsonValueKind.Number && l.TryGetInt32(out int n) && n >= 1)) return LoyaltyRefused;
        if (!one && has) return LoyaltyNotIts;
        if (!card.TryGetProperty("abilities", out var abs) || abs.ValueKind != JsonValueKind.Array) return null;
        foreach (var a in abs.EnumerateArray())
        {
            if (a.ValueKind != JsonValueKind.Object) continue;
            if (a.TryGetProperty("ability", out var given) && HasLoyaltyCost(given)) return CostNotIts;
            if (!HasLoyaltyCost(a)) continue;
            if (!one || !(a.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() == "activated")) return CostNotIts;
            if (a.GetProperty("costs").GetArrayLength() != 1 || NotWithCost.Any(f => a.TryGetProperty(f, out _))) return CostRefused;
        }
        return null;
    }
    private static bool HasLoyaltyCost(JsonElement a) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty("costs", out var cs) && cs.ValueKind == JsonValueKind.Array
        && cs.EnumerateArray().Any(c => c.ValueKind == JsonValueKind.Object && c.TryGetProperty("cost", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() == CostKind);

    internal static object Manifest => new Dictionary<string, object>
    {
        ["since"] = Since, ["type"] = Type, ["field"] = Field, ["loyaltyMin"] = 1, ["loyaltyOnlyOnType"] = true, ["combinesWith"] = DslVocabulary.CombinableCardTypes.OrderBy(s => s, StringComparer.Ordinal).ToArray(),
        ["dfcFace"] = false, ["cost"] = CostKind, ["costField"] = "amount", ["costOnlyCost"] = true, ["costNotWith"] = NotWithCost, ["grantedCost"] = false,
        ["attackCostDefender"] = Covers,
    };

    /// <summary>306.5b: "this permanent enters with a number of loyalty counters on it equal to its printed loyalty number": an entry replacement of the card itself, so every way
    /// in finds it: cast, returned, a token, a copy (its definition's number, never the original's counters: 707.2).</summary>
    internal static List<ReplacementDef>? Lower(List<ReplacementDef>? replacements, int? loyalty)
        => loyalty is not int n ? replacements : (replacements ?? new List<ReplacementDef>())
            .Append(new ReplacementDef(DslVocabulary.EntryEvent, "self", null, null, "enterWithCounters", n, false, null, null, "indefinite") { CounterKind = Counter }).ToList();
    /// <summary>Whether this is the rule of 306.5b and not something the card says.</summary>
    internal static bool IsIntrinsic(ReplacementDef r) => r.CounterKind == Counter;

    /// <summary>"+1", "0", "−2": the loyalty symbol as Oracle text writes it.</summary>
    internal static string Symbol(int n) => n > 0 ? "+" + n : n < 0 ? "\u2212" + -n : "0";

    internal static int LoyaltyOf(GameObject o) => NamedCounters.CountOf(o, Counter);

    /// <summary>Whether the object is a planeswalker now. No effect adds the type (refused at load), so an object whose definition lacks it needs no layers.</summary>
    internal static bool Is(GameObject o, GameState state, CardDatabase cards)
        => cards.AnyPlaneswalker && EffectHooks.TryEffectiveDef(o, state, cards, out var d) && d != null && d.IsPlaneswalker && EffectHooks.HasDerivedType(o, Type, state, cards);

    /// <summary>120.3c, 306.8, 120.4c: the results of damage to a permanent, stated after every replacement and redirection: a planeswalker loses that many loyalty counters, never more
    /// than it has, and only a creature is marked with it (120.3e; 704.5h). Amount stays the damage dealt.</summary>
    internal static DamageDealtEvent Results(DamageDealtEvent dd, GameState state, CardDatabase cards)
    {
        if (dd.Amount <= 0 || dd.RecipientObjectId is not int id || !state.Objects.TryGetValue(id, out var o) || !Is(o, state, cards) || Off(Ablation.Marked)) return dd;
        return dd with { LoyaltyLost = Math.Min(dd.Amount, LoyaltyOf(o)), Unmarked = !EffectHooks.IsCreatureDerived(o, state, cards) };
    }

    /// <summary>Whether a shield for "you and your creatures" leaves this permanent out: damage to a planeswalker isn't damage to its controller.</summary>
    internal static bool OutsideYou(GameObject o, GameState state, CardDatabase cards) => !Off(Ablation.YourShields) && Is(o, state, cards) && !EffectHooks.IsCreatureDerived(o, state, cards);
}

public sealed partial class GameEngine
{
    private bool IsPlaneswalker(GameObject o) => Planeswalkers.Is(o, State, Cards);

    /// <summary>606.3, 606.6: why a loyalty ability of <paramref name="o"/> can't be activated now, cheapest check first, or null.</summary>
    private string? WhyNotLoyalty(int player, GameObject o, int cost, int abilityIndex, string name)
    {
        if (!CanPlaySorcerySpeed(player) && !LoyaltyAtInstantSpeed(o)) return $"{name}: a loyalty ability needs your main phase and an empty stack (606.3).";
        if (State.ActivationsThisTurn is { } used && (Planeswalkers.Off(Planeswalkers.Ablation.PerAbility) ? used.Contains(new ActivationUse(o.Id, abilityIndex)) : used.Contains(ActivationUse.OfLoyalty(o.Id))))
            return $"{name}: a loyalty ability of this permanent was already activated this turn (606.3).";
        if (o.Zone != Zone.Battlefield || Numbers.Add(Planeswalkers.LoyaltyOf(o), cost) < 0) return $"{name} has fewer than {-cost} loyalty counters (606.6).";
        return null;
    }

    /// <summary>606.4: the loyalty cost, paid as the ability is activated: one event for + and −, none for 0.</summary>
    private void PayLoyalty(int sourceId, int cost)
    {
        if (cost != 0) Append(NamedCounters.Changed(State.Objects[sourceId], Planeswalkers.Counter, Numbers.Add(Planeswalkers.LoyaltyOf(State.Objects[sourceId]), cost)));
    }

    // ------------------------------------------------------------------ attacking them

    /// <summary>What this attacker is attacking right now, the one answer for combat damage (510.1b, 506.4c): a player, a planeswalker, or nothing (the planeswalker has left
    /// combat). The defending player stays <see cref="AttackerDecl.DefenderPlayerIndex"/> (508.5).</summary>
    private (int? Player, int? Planeswalker) AttackedNow(AttackerDecl a)
    {
        if (a.PlaneswalkerId is not int w || Planeswalkers.Off(Planeswalkers.Ablation.PlayerHit)) return (a.DefenderPlayerIndex, null);
        return State.Combat?.RemovedFromCombat.Contains(w) != true && State.Objects.TryGetValue(w, out var o) && o.Zone == Zone.Battlefield ? (null, w) : (null, null);
    }

    /// <summary>508.1b: the planeswalkers this player's creatures could be declared as attacking, with what each costs; built once for a declaration, and nothing when nobody has one.</summary>
    private ImmutableArray<AttackablePlaneswalker> AttackablePlaneswalkers(int player)
    {
        ImmutableArray<AttackablePlaneswalker>.Builder? l = null;
        Dictionary<int, ManaCost>? costs = null;
        if (!Cards.AnyPlaneswalker) return ImmutableArray<AttackablePlaneswalker>.Empty; // D108: no walk either
        foreach (var id in State.Battlefield)
        {
            if (!State.Objects.TryGetValue(id, out var o) || !IsPlaneswalker(o)) continue;
            int c = Ctl(o);
            if (c == player || !AliveCheck(c)) continue;
            if (!(costs ??= new()).TryGetValue(c, out var cost)) costs[c] = cost = AttackCostOf(c, planeswalker: true);
            (l ??= ImmutableArray.CreateBuilder<AttackablePlaneswalker>()).Add(new AttackablePlaneswalker(id, c, cost.IsZero ? null : cost) { MaxAttackers = AttackLimitOf(o) });
        }
        return l?.ToImmutable() ?? ImmutableArray<AttackablePlaneswalker>.Empty;
    }

    /// <summary>508.1b (I15): why the planeswalker an attack names can't be attacked, or null (also when it names none).</summary>
    private string? WhyNotAttackable(AttackAssignment a)
    {
        if (a.PlaneswalkerId is not int w) return null;
        if (!State.Objects.TryGetValue(w, out var o) || o.Zone != Zone.Battlefield) return $"Planeswalker {w} is not on the battlefield.";
        if (!IsPlaneswalker(o)) return $"{BlockLabel(w)} is not a planeswalker (508.1b).";
        return Ctl(o) == a.DefenderPlayerIndex ? null : $"{BlockLabel(w)} is not controlled by player {a.DefenderPlayerIndex}: an attack on a planeswalker names its controller as the defender (508.5).";
    }

    // ------------------------------------------------------------------ leaving combat (506.4)

    /// <summary>506.4: a permanent is removed from combat when its controller changes, or when it stops being the attacking or blocking creature or the attacked planeswalker it was.
    /// (One that leaves the battlefield is removed as it moves.) Looked for before anyone gets priority, and only while there is a combat.</summary>
    private void RemoveChangedFromCombat()
    {
        if (State.Combat is not { } c || c.Attackers.IsEmpty || Planeswalkers.Off(Planeswalkers.Ablation.StaysInCombat)) return;
        List<(int Id, string Why)>? gone = null;
        void Look(int id, int controller, bool asPlaneswalker)
        {
            if (c.RemovedFromCombat.Contains(id) || !State.Objects.TryGetValue(id, out var o) || o.Zone != Zone.Battlefield || gone?.Any(g => g.Id == id) == true) return;
            string? why = Ctl(o) != controller ? "506.4: its controller changed" : (asPlaneswalker ? IsPlaneswalker(o) : IsCreature(o)) ? null : asPlaneswalker ? "506.4: it stopped being a planeswalker" : "506.4: it stopped being a creature";
            if (why != null) (gone ??= new()).Add((id, why));
        }
        foreach (var a in c.Attackers)
        {
            if (!a.RemovedFromCombat) Look(a.AttackerId, c.AttackingPlayer, false);
            if (a.PlaneswalkerId is int w) Look(w, a.DefenderPlayerIndex, true);
        }
        foreach (var b in c.Blockers)
            if (c.Attackers.FirstOrDefault(a => a.AttackerId == b.AttackerId) is { } atk) Look(b.BlockerId, atk.DefenderPlayerIndex, false);
        if (gone != null) foreach (var (id, why) in gone) Append(new RemovedFromCombatEvent(0, id, why));
    }

    // ------------------------------------------------------------------ what a player sees

    /// <summary>1.28.0: each planeswalker the previewed combat touched: attacked, or dealt damage from <paramref name="from"/> on.</summary>
    private ImmutableArray<PlaneswalkerOutcome> PlaneswalkerOutcomes(GameState at, int from)
    {
        var ids = (State.Combat?.Attackers ?? ImmutableArray<AttackerDecl>.Empty).Where(a => a.PlaneswalkerId != null).Select(a => a.PlaneswalkerId!.Value)
            .Concat(_log.Skip(from).SelectMany(e => e switch
            {
                AttackersDeclaredEvent d => d.Assignments.Where(a => a.PlaneswalkerId != null).Select(a => a.PlaneswalkerId!.Value),
                DamageDealtEvent { LoyaltyLost: not null, RecipientObjectId: int r } => new[] { r },
                _ => Enumerable.Empty<int>(),
            })).Distinct().OrderBy(x => x);
        var l = ImmutableArray.CreateBuilder<PlaneswalkerOutcome>();
        foreach (int id in ids)
        {
            if (!at.Objects.TryGetValue(id, out var o)) continue;
            bool here = State.Objects.TryGetValue(id, out var now) && now.Zone == Zone.Battlefield;
            l.Add(new PlaneswalkerOutcome(id, o.DefinitionId, EffectHooks.DerivedController(o, at, Cards), Planeswalkers.LoyaltyOf(o), here ? Planeswalkers.LoyaltyOf(now!) : 0,
                Numbers.Sum(_log.Skip(from).OfType<DamageDealtEvent>().Where(d => d.RecipientObjectId == id), d => d.Amount),
                _log.Skip(from).OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == id && m.FromZone == Zone.Battlefield && m.NewObject.Zone == Zone.Graveyard)));
        }
        return l.ToImmutable();
    }

    /// <summary>1.28.0 (review of PR 47, R2): a permanent whose copy effect dropped a supertype (Helm of the Host's token "isn't legendary") shows its own text; the card's would
    /// still say it. Null for every other permanent, which then costs nothing.</summary>
    private string? OwnTextOf(GameObject o)
        => EffectHooks.CopyEntryFor(o, State)?.ExceptSupertypes is { IsEmpty: false } && EffectHooks.TryEffectiveDef(o, State, Cards, out var d) && d != null ? Describe.Card(d with { TypeLine = d.IsLegendary ? d.TypeLine : d.TypeLine.Replace(CopyTokens.Legendary + " ", "", StringComparison.Ordinal) }, Cards) : null;
}
