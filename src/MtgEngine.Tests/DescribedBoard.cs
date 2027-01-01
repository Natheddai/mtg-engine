using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>D127: a board for one effect on a described permanent ("target attacking creature with flying"): one permanent that fits and, for each word of the description, one that fails by that
/// word alone. What fits is judged here, by <see cref="Fits"/>, and not by the engine's own selector code. Used by check-card (CheckDescribed) and by DescribedTargetTests.</summary>
internal static class DescribedBoard
{
    /// <summary>A permanent as the board shows it. Lists are words with a space between; State: "", tapped, attacking or blocking.</summary>
    internal sealed record Look(string Types = "Creature", string Subs = "Scout", string Super = "", string Colors = "", string Keywords = "", int Power = 2, int Toughness = 2, int Cost = 2, int Seat = 1, bool Token = false, string State = "")
    {
        private static string[] W(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        internal string[] TypeList => W(Types); internal string[] SubList => W(Subs); internal string[] SuperList => W(Super); internal string[] ColorList => W(Colors); internal string[] KeywordList => Keywords.Split(',', StringSplitOptions.RemoveEmptyEntries);
        internal bool Creature => TypeList.Contains("Creature");
        /// <summary>Can this permanent be made from one ordinary card of a test file, and stand where State says?</summary>
        internal bool Possible => Cost >= ColorList.Length && Toughness >= 1 && SubList.All(s => SubOf(s) is var t && (TypeList.Contains(t) || t == "Creature" && TypeList.Contains("Kindred")))
            && (!TypeList.Contains("Land") || TypeList.Length == 1 && Colors == "" && Cost == 0) && (Creature || Power == 2 && Toughness == 2 && Keywords == "" && State is "" or "tapped" && SubList.All(s => SubOf(s) != "Creature"))
            && (Super != "Basic" || TypeList.Contains("Land")) && !(State == "attacking" && KeywordList.Contains("defender")) && !TypeList.Contains("Planeswalker") && !SubList.Contains("Aura");
        internal int Apart(Look o) => new[] { Types != o.Types, Subs != o.Subs, Super != o.Super, Colors != o.Colors, Keywords != o.Keywords, Power != o.Power, Toughness != o.Toughness, Cost != o.Cost, Seat != o.Seat, Token != o.Token, State != o.State }.Count(x => x);
        internal string Json(string id)
        {
            static string L(IEnumerable<string> s) => "[" + string.Join(",", s.Select(x => "\"" + x + "\"")) + "]";
            string cost = TypeList.Contains("Land") ? "" : ",\"manaCost\":\"" + (Cost > ColorList.Length || Cost == 0 ? "{" + (Cost - ColorList.Length) + "}" : "") + string.Concat(ColorList.Select(c => "{" + c + "}")) + "\"";
            return "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\"" + cost + ",\"types\":" + L(TypeList) + (Super == "" ? "" : ",\"supertypes\":" + L(SuperList)) + ",\"subtypes\":" + L(SubList)
                + (Creature ? ",\"power\":" + Power + ",\"toughness\":" + Toughness : "") + (Keywords == "" ? "" : ",\"keywords\":" + L(KeywordList)) + ",\"abilities\":[]}";
        }
    }
    private static string SubOf(string sub) => sub switch
    {
        "Vehicle" or "Equipment" or "Treasure" or "Food" or "Clue" or "Blood" or "Map" => "Artifact", "Aura" or "Shrine" or "Curse" => "Enchantment",
        "Plains" or "Island" or "Swamp" or "Mountain" or "Forest" or "Desert" or "Gate" or "Cave" => "Land", _ => "Creature",
    };

    /// <summary>A description with a word this board can't show.</summary>
    internal sealed class NotShown(string what) : Exception(what);

    private static string[] List(JsonElement v) => v.EnumerateArray().Select(x => x.GetString()!).ToArray();
    /// <summary>Does the permanent fit the description, for an ability or spell of player 0? Each word as the card text says it; <paramref name="but"/>: that word aside.</summary>
    internal static bool Fits(Look p, JsonElement sel, string? but = null) => sel.EnumerateObject().All(f => f.Name == but || f.Name switch
    {
        "of" or "mode" or "other" => true, // the card itself is tried apart
        "types" => List(f.Value).All(p.TypeList.Contains), "anyTypes" => List(f.Value).Any(p.TypeList.Contains), "notTypes" => !List(f.Value).Any(p.TypeList.Contains),
        "subtypes" => List(f.Value).All(p.SubList.Contains), "anySubtypes" => List(f.Value).Any(p.SubList.Contains), "notSubtypes" => !List(f.Value).Any(p.SubList.Contains),
        "supertypes" => List(f.Value).All(p.SuperList.Contains), "notSupertypes" => !List(f.Value).Any(p.SuperList.Contains),
        "colors" => List(f.Value).All(p.ColorList.Contains), "notColors" => !List(f.Value).Any(p.ColorList.Contains),
        "anyKeywords" => List(f.Value).Any(p.KeywordList.Contains), "notKeywords" => !List(f.Value).Any(p.KeywordList.Contains),
        "controller" => f.Value.GetString() switch { "you" => p.Seat == 0, "opponent" => p.Seat != 0, _ => true },
        "token" => p.Token == f.Value.GetBoolean(), "attacking" => p.State == "attacking" == f.Value.GetBoolean(),
        "state" => List(f.Value).All(s => s switch { "attacking" or "blocking" => p.State == s, "tapped" => p.State is "tapped" or "attacking", _ => p.State is "" or "blocking" }),
        "stats" => f.Value.EnumerateArray().All(t => (t.GetProperty("stat").GetString() switch { "manaValue" => p.Cost, "power" => p.Power, _ => p.Toughness }) is var n && (t.GetProperty("stat").GetString() == "manaValue" || p.Creature)
            && t.GetProperty("value").GetInt32() is var v && t.GetProperty("op").GetString() switch { "<=" => n <= v, ">=" => n >= v, _ => n == v }),
        "anyOf" => f.Value.EnumerateArray().Any(m => Fits(p, m)),
        _ => throw new NotShown(f.Name),
    });

    /// <summary>Every permanent worth trying for the description: each word of it taken and left, everything else as plain as can be.</summary>
    private static List<Look> Looks(JsonElement sel)
    {
        var words = new List<JsonProperty>();
        void Read(JsonElement s) { foreach (var f in s.EnumerateObject()) { words.Add(f); if (f.Name == "anyOf") foreach (var m in f.Value.EnumerateArray()) Read(m); } }
        Read(sel);
        IEnumerable<string[]> Of(params string[] names) => words.Where(w => names.Contains(w.Name)).Select(w => List(w.Value));
        List<string> Pick(IEnumerable<string> plain, string join, params string[] names) => plain.Concat(Of(names).Select(l => string.Join(join, l))).Concat(Of(names).SelectMany(l => l)).Distinct().ToList();
        var types = Pick(new[] { "Creature", "Artifact", "Enchantment", "Land" }, " ", "types", "anyTypes", "notTypes");
        foreach (var no in Of("notTypes").SelectMany(l => l).Where(t => t != "Land")) types.AddRange(types.Where(t => t != "Land" && !t.Contains(no)).Select(t => no + " " + t).ToList());
        var subs = Pick(new[] { "", "Scout" }, " ", "subtypes", "anySubtypes", "notSubtypes"); var supers = Pick(new[] { "" }, " ", "supertypes", "notSupertypes");
        var colors = Pick(words.Any(w => w.Name is "colors") ? new[] { "", "W", "R" } : new[] { "" }, " ", "colors", "notColors"); var kws = Pick(new[] { "" }, ",", "anyKeywords", "notKeywords");
        List<int> Num(string stat, int usual, int least) => new[] { usual }.Concat(words.Where(w => w.Name == "stats").SelectMany(w => w.Value.EnumerateArray()).Where(t => t.GetProperty("stat").GetString() == stat)
            .Select(t => t.GetProperty("value").GetInt32()).SelectMany(v => new[] { v, v + 1, v - 1 })).Where(n => n >= least).Distinct().ToList();
        var states = new[] { "" }.Concat(words.Any(w => w.Name == "attacking") ? new[] { "attacking" } : Array.Empty<string>()).Concat(Of("state").SelectMany(l => l).Select(s => s == "untapped" ? "tapped" : s)).Distinct().ToList();
        return (from st in states from seat in new[] { 1, 0 } from tk in words.Any(w => w.Name == "token") ? new[] { false, true } : new[] { false } from ty in types from su in subs from sp in supers from c in colors from k in kws
                from p in Num("power", 2, 0) from t in Num("toughness", 2, 1) from mv in ty == "Land" ? new List<int> { 0 } : Num("manaValue", Math.Max(2, c.Split(' ').Length), 0)
                let l = new Look(ty, su, sp, c, k, p, t, mv, seat, tk, st) where l.Possible select l).ToList();
    }

    /// <summary>One permanent that fits, and for each word of the description one that fails by that word alone (where there is one). <paramref name="accept"/>: what else the one that fits must be.</summary>
    internal static (Look Fit, List<(string Word, Look Look)> Misses) Find(JsonElement sel, Func<Look, bool>? accept = null)
    {
        var all = Looks(sel);
        var fit = all.FirstOrDefault(l => Fits(l, sel) && (accept == null || accept(l))) ?? throw new NotShown("nothing here fits");
        var misses = new List<(string, Look)>();
        foreach (var f in sel.EnumerateObject())
            if (f.Name is not ("of" or "mode" or "other") && all.Where(l => !Fits(l, sel) && Fits(l, sel, f.Name) && (l.State is not ("attacking" or "blocking") || Attacks(l) == (Attacks(fit) ?? Attacks(l)))).OrderBy(l => l.Apart(fit)).FirstOrDefault() is { } miss) misses.Add((f.Name, miss));
        return (fit, misses);
    }
    /// <summary>The player whose turn it must be: an attacker's controller, or a blocker's opponent.</summary>
    private static int? Attacks(Look l) => l.State == "attacking" ? l.Seat : l.State == "blocking" ? 1 - l.Seat : null;

    private const string Mob = "dt_mob";
    private static readonly string MobJson = new Look().Json(Mob);
    internal static CardDatabase With(CardDatabase db, IEnumerable<Look> looks, params CardDefinition[] also)
        => new(db.All.Concat(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.50\",\"cards\":[" + string.Join(",", looks.Select((l, i) => l.Json("dt_" + i)).Append(MobJson)) + "]}").All)
            .Prepend(CheckModes.FuzzPlateau).Concat(also).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()));

    /// <summary>A two-player game in which the looks stand as they say, the card is in that zone, and player 0 has priority with mana. The ids: the card's, then each look's.</summary>
    internal static (GameEngine Eng, int Card, int[] Ids) Set(CardDatabase with, IReadOnlyList<Look> looks, string card, Zone zone, ulong seed = 9950, bool spare = false)
    {
        int active = looks.Select(Attacks).FirstOrDefault(a => a != null) ?? 0;
        var mobs = looks.Count(l => l.State == "blocking");
        var perms = looks.Select((l, i) => (l.Seat, "dt_" + i)).Concat(Enumerable.Repeat((active, Mob), mobs)).Concat(Enumerable.Repeat((0, Mob), 2)).ToList(); // two more of player 0's, for what a cost asks
        if (zone == Zone.Battlefield) perms.Add((0, card));
        var eng = WardTests.BoardOn(with, seed, new[] { 2, 0 }, perms.Where(p => !(p.Item2.StartsWith("dt_", StringComparison.Ordinal) && p.Item2 != Mob && looks[int.Parse(p.Item2[3..])].Token)).ToArray(), (zone == Zone.Battlefield ? Array.Empty<string>() : new[] { card }).Concat(spare ? new[] { Mob } : Array.Empty<string>()).ToArray()); // spare: four more cards in the deck, to hold or to cast
        for (int i = 0; i < looks.Count; i++)
            if (looks[i].Token) eng.TestFact(new TokenCreatedEvent(0, new GameObject(eng.State.NextObjectId, "dt_" + i, looks[i].Seat, looks[i].Seat, Zone.Battlefield, false, 0, 0, eng.State.TurnNumber) { IsToken = true }, "setup", null));
        ActivatedAbilityTests.NextMain(eng, 0); if (active != 0 || looks.Any(l => Attacks(l) != null)) ActivatedAbilityTests.NextMain(eng, active); // nothing is summoning sick, and all is untapped
        int On(string id) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id);
        var ids = looks.Select((_, i) => On("dt_" + i)).ToArray();
        if (looks.Any(l => Attacks(l) != null))
        {
            var mob = eng.State.Battlefield.Where(x => eng.State.Objects[x] is { DefinitionId: Mob } o && o.ControllerIndex == active).Take(mobs).ToList();
            var dar = TestHelpers.PassToDeclare(eng, active);
            WardTests.Ok(eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, active, ids.Where((_, i) => looks[i].State == "attacking").Concat(mob).Select(a => new AttackAssignment(a, 1 - active)).ToImmutableArray())));
            if (mobs > 0)
            {
                TestHelpers.PassUntil(eng, e => e.Pending is DeclareBlockersRequest);
                var dbr = (DeclareBlockersRequest)eng.Pending!; var blocks = ids.Where((_, i) => looks[i].State == "blocking").Select((b, n) => new BlockAssignment(b, mob[n]));
                WardTests.Ok(eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex, blocks.ToImmutableArray())));
            }
        }
        for (int i = 0; i < looks.Count; i++) if (looks[i].State == "tapped") eng.TestFact(new ObjectTappedEvent(0, ids[i], true));
        foreach (var col in new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green, ManaColor.Colorless }) eng.TestFact(new ManaAddedEvent(0, 0, col, 9));
        WardTests.PassTo(eng, 0);
        return (eng, zone == Zone.Battlefield ? On(card) : zone == Zone.Hand ? WardTests.Put(eng, 0, card, Zone.Hand) : eng.State.Objects.Values.First(o => o.OwnerIndex == 0 && o.DefinitionId == card && o.Zone is Zone.Library).Id, ids);
    }

    /// <summary>Player 0 casts the spell, or uses the ability, or puts the card onto the battlefield (its trigger then goes on the stack): what it may target. Null: it took its one target unasked, or has none.</summary>
    internal static ImmutableArray<TargetOption>? Start(GameEngine eng, string place, int card, int index, out string? refused)
    {
        refused = null;
        if (place == "triggered") eng.TestMoveObject(card, Zone.Battlefield);
        else
        {
            WardTests.PassTo(eng, 0);
            var pr = (PriorityActionRequest)eng.Pending!;
            var r = eng.SubmitDecision(place == "spell" ? new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, card) : new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, card, index));
            if (!r.Ok) { refused = r.Rejection?.Reason; return null; }
        }
        for (int i = 0; i < 8; i++)
            switch (eng.Pending)
            {
                case ChooseXRequest q: WardTests.Ok(eng.SubmitDecision(new ChooseXResponse(q.RequestId, 0, Math.Min(2, q.Most)))); break;
                case AbilityCostChoiceRequest q: WardTests.Ok(eng.SubmitDecision(new AbilityCostChoiceResponse(q.RequestId, 0, 0))); break;
                case TargetSelectionRequest q: return q.Options;
                case AbilityTargetsRequest q: return q.Options;
                default: return null;
            }
        return null;
    }
    internal static void Choose(GameEngine eng, int id)
    {
        var t = ImmutableArray.Create(new Target(TargetType.Permanent, id)); int q = eng.Pending!.RequestId;
        WardTests.Ok(eng.SubmitDecision(eng.Pending is TargetSelectionRequest ? new TargetSelectionResponse(q, 0, t) : new AbilityTargetsResponse(q, 0, t)));
    }
    /// <summary>Pays what is still asked; "you may" is answered yes as the stack resolves.</summary>
    internal static void Pay(GameEngine eng)
    {
        for (int i = 0; i < 8 && eng.Pending is { } p and not PriorityActionRequest; i++)
            WardTests.Ok(eng.SubmitDecision(p switch
            {
                AbilityCostChoiceRequest q => new AbilityCostChoiceResponse(q.RequestId, 0, 0),
                AbilityManaPaymentRequest q => new AbilityManaPaymentResponse(q.RequestId, 0, 0),
                ManaPaymentRequest q => new ManaPaymentResponse(q.RequestId, 0, null),
                ManaSourcesRequest q => new ManaSourcesResponse(q.RequestId, 0, q.Suggested),
                _ => throw new Exception($"{p.GetType().Name} while paying"),
            }));
    }
    /// <summary>Permanents for a board of some other stage: one that fits the spell's described target and stands still; none for any other card, or where it must be in combat.</summary>
    internal static (CardDatabase With, (int, string)[] Perms) Beside(CardDatabase db, CardDefinition def)
    {
        if (!CheckDescribed.Spell(def)) return (db, Array.Empty<(int, string)>());
        try { using var d = JsonDocument.Parse(def.TargetQuality!); var (fit, _) = Find(d.RootElement, l => l.State == "" && !l.Token); return (With(db, new[] { fit }), new[] { (fit.Seat, "dt_0") }); }
        catch (NotShown) { return (db, Array.Empty<(int, string)>()); }
    }
    internal static void Resolve(GameEngine eng, bool yes = true)
    {
        for (int i = 0; i < 40 && !(eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty); i++)
            if (eng.Pending is OptionalEffectRequest o) WardTests.Ok(eng.SubmitDecision(new OptionalEffectResponse(o.RequestId, o.PlayerIndex, yes)));
            else if (eng.Pending is PriorityActionRequest p) WardTests.Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)));
            else TestHelpers.AutoHandleNonPriority(eng);
    }

    /// <summary>What the effect did to the permanent, or null when it did nothing of its kind: read from the state after it, against the state before.</summary>
    internal static string? Did(GameState was, GameEngine eng, CardDatabase db, AbilityEffect e, int id)
    {
        var s = eng.State; var b = was.Objects[id]; bool there = s.Objects.TryGetValue(id, out var o) && o.Zone == Zone.Battlefield;
        Zone? To() => eng.Log.OfType<ObjectMovedZoneEvent>().LastOrDefault(m => m.OldObjectId == id)?.NewObject.Zone;
        switch (e.Effect)
        {
            case CardEffect.DestroyTargetCreature or CardEffect.DestroyGroup: return !there && To() == Zone.Graveyard ? "destroyed" : null;
            case CardEffect.MoveZoneTo: return !there && (To() == e.Destination || b.IsToken) ? e.Destination == Zone.Hand ? "returned" : "exiled" : null;
            case CardEffect.DamageAny: return !there && To() == Zone.Graveyard || there && o!.Damage > b.Damage || there && o!.Counters != b.Counters ? "damaged" : null;
            case CardEffect.TapTarget: return there && o!.Tapped && !b.Tapped ? "tapped" : null;
            case CardEffect.UntapTarget or CardEffect.UntapGroup: return there && !o!.Tapped && b.Tapped ? "untapped" : null;
            case CardEffect.AddCounters: return there && o!.PlusOneCounters > b.PlusOneCounters ? "countered" : null;
            case CardEffect.Pump: return !there && To() == Zone.Graveyard || there && (EffectHooks.FullPower(o!, s, db), EffectHooks.FullToughness(o!, s, db)) != (EffectHooks.FullPower(b, was, db), EffectHooks.FullToughness(b, was, db)) ? "pumped" : null;
            case CardEffect.GrantKeyword: return there && (e.Keywords ?? ImmutableArray.Create(e.Keyword!)).All(k => EffectHooks.HasKeyword(o!, k, s, db) || GroupRules.Holds(o!, k, s, db)) ? "granted" : null;
            default: throw new NotShown(e.Effect.ToString());
        }
    }
}
