using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>check-card's stage for one effect on a described permanent, or on the ability's own (D127): the spell is cast, the ability used, or the trigger made (by letting the card enter), once,
/// with one permanent that fits beside one for each word of the description that fails by it. Only the one that fits may be offered, and the effect must happen to it.</summary>
internal static class CheckDescribed
{
    internal sealed record Use(string Place, int Index, AbilityEffect Effect, string? Target);
    private static readonly CardEffect[] Effects = { CardEffect.AddCounters, CardEffect.DamageAny, CardEffect.DestroyTargetCreature, CardEffect.GrantKeyword, CardEffect.MoveZoneTo, CardEffect.Pump, CardEffect.TapTarget, CardEffect.UntapTarget, CardEffect.DestroyGroup, CardEffect.UntapGroup };

    internal static bool Applies(ActivatedDef a) => a.Effects.Count == 1 && Effects.Contains(a.Primary.Effect) && (Group(a.Primary) || a.Primary is { Word: "target", TargetQuality: not null } || Older(a) || DescribedTargets.OnItself(a.Primary)
        || a.Primary is { Word: "self", Effect: CardEffect.AddCounters, CounterKind: "p1p1" } or { Word: "self", Effect: CardEffect.GrantKeyword, Keywords.Length: > 1 });
    /// <summary>D133: one effect on every permanent described: nothing is chosen, the one that fits is hit and the others aren't.</summary>
    internal static bool Group(AbilityEffect e) => e is { Word: "group", GroupSelector: not null };
    /// <summary>0.3.91: "target legendary creature", an older shape (0.3.37) the smoke scenario has no creature for (Sword of the Chosen); one with a stat is CheckStatTarget's.</summary>
    private static bool Older(ActivatedDef a) => a.Primary is { Word: "targetCreature", Effect: CardEffect.Pump, TargetQuality: { } q } && EffectHooks.ParseSelectorCached(q) is { Supertypes.IsDefaultOrEmpty: false, Stats.IsDefaultOrEmpty: true };
    private static string? Target(ActivatedDef a) => Group(a.Primary) ? a.Primary.GroupSelector : !Older(a) ? a.Primary.TargetQuality : "{\"of\":\"permanent\",\"mode\":\"target\",\"types\":[\"Creature\"],\"supertypes\":" + JsonDocument.Parse(a.Primary.TargetQuality!).RootElement.GetProperty("supertypes").GetRawText() + "}";
    private static AbilityEffect? Of(TriggerDef t) => t is { Effect: CardEffect.EffectList, Pump.List: { } l } && Effects.Contains(l[0].Effect) && (l.Length == 1 && Group(l[0]) || l.Length == 1 && l[0].Word is "target" or "self" || l.Length == 2 && l[0].Word == ZoneReturnWords.ExileUntil)
        && (t.TargetSpec != null || l[0].Word is "self" or "group") ? l[0] : null; // an older shape's target too (D87): its description is the trigger's
    internal static bool Spell(CardDefinition def) => def is { SpellTargetWord: "targetPermanent", TargetQuality: not null, SpellEffects.Length: 1 } && def.SpellEffects.Value[0].Word == "target";

    internal static IEnumerable<Use> Uses(CardDefinition def)
    {
        if (Spell(def)) yield return new("spell", 0, def.SpellEffects!.Value[0], def.TargetQuality);
        if (def is { SpellEffects.Length: 1, Modal: null, TargetsRequired: 0 } && Group(def.SpellEffects.Value[0]) && Effects.Contains(def.SpellEffects.Value[0].Effect)) yield return new("spell", 0, def.SpellEffects.Value[0], def.SpellEffects.Value[0].GroupSelector);
        foreach (var a in def.Activated ?? new List<ActivatedDef>()) if (Applies(a)) yield return new("activated", a.Index, a.Primary, Target(a));
        int i = 0;
        foreach (var t in def.Triggers ?? new List<TriggerDef>()) { if (Of(t) is { } e) yield return new("triggered", i, e, Group(e) ? e.GroupSelector : t.TargetSpec); i++; }
    }

    internal static string Run(CardDatabase db, CardDefinition def)
    {
        if (def.FrontFaceOf != null) return "";
        string said = "";
        foreach (var u in Uses(def))
            try { said += "; " + One(db, def, u); }
            catch (DescribedBoard.NotShown no) { said += $"; a described {u.Place} effect not tried ({no.Message})"; }
        return said;
    }

    private static string One(CardDatabase db, CardDefinition def, Use u)
    {
        string what = u.Place + " " + u.Effect.Effect;
        var ab = u.Place == "activated" ? def.Activated!.First(a => a.Index == u.Index) : null;
        bool on = ab != null && ab.Zone == "battlefield";
        if (u.Place == "triggered" && def.Subtypes?.Contains("Aura") == true) throw new DescribedBoard.NotShown("an Aura enters on its host");
        var looks = new List<DescribedBoard.Look>(); var words = new List<string>(); bool other = false, group = Group(u.Effect);
        if (u.Target != null)
        {
            using var d = JsonDocument.Parse(u.Target);
            bool tap = u.Effect.Effect == CardEffect.TapTarget, untap = u.Effect.Effect is CardEffect.UntapTarget or CardEffect.UntapGroup;
            var (fit, misses) = DescribedBoard.Find(d.RootElement, l => (!tap || l.State is "" or "blocking") && !(u.Effect.Effect == CardEffect.GrantKeyword && l.KeywordList.Contains(u.Effect.Keyword)));
            if (untap && fit.State == "" && DescribedBoard.Fits(fit with { State = "tapped" }, d.RootElement)) fit = fit with { State = "tapped" };
            looks.Add(fit); looks.AddRange(misses.Select(m => untap && group && m.Look.State == "" && m.Word != "state" ? m.Look with { State = "tapped" } : m.Look)); words.AddRange(misses.Select(m => m.Word));
            other = d.RootElement.TryGetProperty("other", out _);
        }
        if (ab?.Costs.SacrificeSelector is { } toll) // 701.21a: something of player 0's for the cost, last, so that the one that fits isn't taken first
        {
            using var c = JsonDocument.Parse(toll);
            var paid = DescribedBoard.Find(c.RootElement, l => l is { State: "" }).Fit with { Seat = 0 };
            if (paid.Apart(new DescribedBoard.Look(Seat: 0)) > 0) looks.Add(paid); // else the board has two already
        }
        var used = u.Place != "triggered" ? def : def with { Triggers = new List<TriggerDef> { new(TriggerEvent.EntersBattlefield, CardEffect.EffectList, TargetSpec: group ? null : u.Target, Pump: def.Triggers![u.Index].Pump) }, Activated = null };
        var with = DescribedBoard.With(db, looks, used);
        var (eng, me, ids) = DescribedBoard.Set(with, looks, def.Id, on ? Zone.Battlefield : u.Place == "triggered" ? Zone.Library : Zone.Hand);
        if (ab != null)
        {
            var k = ab.Costs;
            if (k.RemoveP1P1 > 0) eng.TestSetCounters(me, k.RemoveP1P1);
            if (k.RemoveNamed is { } rn) eng.TestSetCounters(me, rn.Count, rn.Name);
            if (k.Loyalty is int l) eng.TestSetCounters(me, Math.Max(0, -l) + 1, Planeswalkers.Counter);
            if (u.Effect is { Word: "self", Effect: CardEffect.UntapTarget } && !k.Tap || k.Untap) eng.TestFact(new ObjectTappedEvent(0, me, true));
        }
        var options = DescribedBoard.Start(eng, u.Place, me, u.Index, out string? refused);
        if (refused != null) return ab?.IfCondV06 != null || ab?.IfControlsDef != null || ab?.IfControlsCommander == true ? what + " not tried (its condition)" : throw new Exception($"{what}: {refused}");
        if (u.Place == "triggered") me = eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == def.Id).DefaultIfEmpty(me).Max();
        int hit = me;
        if (u.Target != null)
        {
            hit = ids[0];
            if (group) { if (options != null) throw new Exception($"{what}: asks for a target"); }
            else if (options is { } o)
            {
                if (!o.Any(x => x.Id == hit)) throw new Exception($"{what}: {looks[0]} fits and is not offered as its target");
                for (int i = 1; i <= words.Count; i++) if (o.Any(x => x.Id == ids[i])) throw new Exception($"{what}: {looks[i]} is offered as its target, but fails by '{words[i - 1]}'");
                if (other && o.Any(x => x.Id == me)) throw new Exception($"{what}: \"another\" offers the permanent itself");
                DescribedBoard.Choose(eng, hit);
            }
            else if (eng.State.Stack.LastOrDefault() is not { Targets: { Length: 1 } one } || one[0].Id != hit) throw new Exception($"{what}: asked for no target, and its target isn't the one that fits ({eng.Pending?.GetType().Name})");
        }
        DescribedBoard.Pay(eng);
        if (u.Place == "triggered" && u.Effect is { Word: "self", Effect: CardEffect.UntapTarget }) eng.TestFact(new ObjectTappedEvent(0, me, true));
        if (eng.State.Stack.IsEmpty) throw new Exception($"{what}: nothing went on the stack");
        int sid = eng.State.Stack.Last().StackId; var was = eng.State;
        if (!was.Battlefield.Contains(hit)) return what + " used; its own permanent had left as its cost"; // 400.7
        DescribedBoard.Resolve(eng);
        var end = eng.Log.OfType<SpellResolvedEvent>().LastOrDefault(x => x.StackId == sid) ?? throw new Exception($"{what}: never resolved");
        if (end.Outcome == SpellOutcome.Fizzle) throw new Exception($"{what}: its target no longer fits as it resolves");
        bool none = (u.Effect.Amount ?? u.Effect.PowerAmount ?? u.Effect.ToughnessAmount) != null; // a counted amount may be 0 here
        string did = DescribedBoard.Did(was, eng, with, u.Effect, hit) ?? (none ? "counted nothing" : throw new Exception($"{what}: nothing happened to {(u.Target == null ? "its own permanent" : looks[0].ToString())}"));
        if (group)
        {
            for (int i = 1; i <= words.Count; i++) if (DescribedBoard.Did(was, eng, with, u.Effect, ids[i]) is { } wrong) throw new Exception($"{what}: {looks[i]} was {wrong}, but fails by '{words[i - 1]}'");
            if (other && was.Battlefield.Contains(me) && !(u.Effect.Effect == CardEffect.GrantKeyword && (u.Effect.Keywords ?? ImmutableArray.Create(u.Effect.Keyword!)).All(k => EffectHooks.HasKeyword(was.Objects[me], k, was, with))) && DescribedBoard.Did(was, eng, with, u.Effect, me) != null) throw new Exception($"{what}: \"other\" took the permanent itself");
        }
        if (u.Effect.Word == ZoneReturnWords.ExileUntil)
        { // 610.3: it comes back when the permanent leaves
            eng.TestMoveObject(me, Zone.Graveyard); DescribedBoard.Resolve(eng);
            if (!looks[0].Token && !eng.State.Battlefield.Any(x => eng.State.Objects[x].DefinitionId == "dt_0")) throw new Exception($"{what}: the card didn't return as the permanent left");
            did += " and came back";
        }
        FuzzTests.ValidateState(eng);
        return $"{what}: {(u.Target == null ? "its own permanent" : "a permanent that fits")} {did}" + (words.Count == 0 ? "" : $", and one that fails by {string.Join(", ", words)} not {(group ? "touched" : "offered")}");
    }
}
