using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>check-card's stage for an activated ability that describes its target by power, toughness or mana value ("target creature with power 2 or less"): used once on a creature
/// that fits, beside one that doesn't, whatever kind of permanent has it. Without this stage a creature or land passes unused, and an ability that never finds a target goes unseen.</summary>
internal static class CheckStatTarget
{
    private const string Fits = "smoke_fits", Not = "smoke_fits_not";
    internal static bool Applies(ActivatedDef a) => Tests(a) is { Length: > 0 };
    private static ImmutableArray<StatTest>? Tests(ActivatedDef a)
        => a.TargetsRequired > 0 && a.Zone == "battlefield" && a.Primary.Word != "target" && a.Primary.TargetQuality is { } q && EffectHooks.ParseSelectorCached(q).Stats is { IsDefaultOrEmpty: false } s ? s : null;

    internal static string Run(CardDatabase db, CardDefinition def)
    {
        if (def.FrontFaceOf != null || def.Activated == null) return "";
        int used = 0;
        foreach (var a in def.Activated) if (Applies(a)) { Use(db, def, a); used++; }
        return used == 0 ? "" : $"; {used} abilit{(used == 1 ? "y" : "ies")} used on a creature that fits, and refused on one that doesn't";
    }

    /// <summary>A number for each stat that every test on it passes, or for <paramref name="miss"/> one that fails.</summary>
    private static int Number(ImmutableArray<StatTest> tests, string stat, int usual, bool miss = false)
    {
        bool Ok(int n) => tests.Where(t => t.Stat == stat).All(t => t.Op switch { "<=" => n <= t.Value, ">=" => n >= t.Value, _ => n == t.Value });
        return new[] { usual }.Concat(Enumerable.Range(1, 20)).Append(0).First(n => Ok(n) != miss);
    }
    private static string Creature(string id, Selector sel, int power, int toughness, int cost)
    {
        static string List(IEnumerable<string> s) => "[" + string.Join(",", s.Select(x => "\"" + x + "\"")) + "]";
        var subs = (sel.Subtypes.IsDefault ? ImmutableArray<string>.Empty : sel.Subtypes).Concat(sel.AnySubtypes.IsDefaultOrEmpty ? Array.Empty<string>() : sel.AnySubtypes.Take(1)).ToList();
        return "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"{" + cost + "}\",\"types\":[\"Creature\"]" + (sel.Supertypes.IsDefaultOrEmpty ? "" : ",\"supertypes\":" + List(sel.Supertypes))
            + ",\"subtypes\":" + List(subs.Count > 0 ? subs : new List<string> { "Scout" }) + ",\"power\":" + power + ",\"toughness\":" + toughness + ",\"abilities\":[]}";
    }

    private static void Use(CardDatabase db, CardDefinition def, ActivatedDef a)
    {
        var sel = EffectHooks.ParseSelectorCached(a.Primary.TargetQuality!); var tests = Tests(a)!.Value;
        int p = Number(tests, "power", 2), t = Math.Max(1, Number(tests, "toughness", 9)), c = Number(tests, "manaValue", 3); string off = tests[0].Stat;
        int P(string stat, int usual) => stat == off ? Number(tests, stat, usual, miss: true) : usual;
        string helpers = "{\"schemaVersion\":\"0.44\",\"cards\":[" + Creature(Fits, sel, p, t, c) + "," + Creature(Not, sel, P("power", p), P("toughness", t), P("manaValue", c)) + "]}";
        var with = new CardDatabase(db.All.Concat(DslLoader.LoadFromJson(helpers).All).Prepend(CheckModes.FuzzPlateau).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()));
        int owner = sel.Controller == "opponent" ? 1 : 0;
        var eng = WardTests.BoardOn(with, 9950, new[] { 2, 0 }, new[] { (owner, Fits), (owner, Not), (0, def.Id) }, Array.Empty<string>());
        WardTests.PassTo(eng, 0);
        int On(string id) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id);
        int me = On(def.Id), yes = On(Fits), no = On(Not);
        eng.TestFact(new ObjectTappedEvent(0, me, false)); ActivatedAbilityTests.NextMain(eng, 0); // no longer summoning sick, and untapped
        foreach (var col in new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green, ManaColor.Colorless }) eng.TestFact(new ManaAddedEvent(0, 0, col, 6));
        WardTests.PassTo(eng, 0);
        var pr = (PriorityActionRequest)eng.Pending!;
        var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateAbility, me, a.Index));
        if (!r.Ok) { if (a.IfCondV06 != null) return; throw new Exception($"ability #{a.Index}: {r.Rejection?.Reason}"); } // a condition this stage can't meet
        for (int i = 0; i < 6 && eng.Pending is not AbilityTargetsRequest; i++)
            switch (eng.Pending)
            {
                case AbilityCostChoiceRequest q: WardTests.Ok(eng.SubmitDecision(new AbilityCostChoiceResponse(q.RequestId, 0, 0))); break;
                case ChooseXRequest q: WardTests.Ok(eng.SubmitDecision(new ChooseXResponse(q.RequestId, 0, q.Least))); break;
            }
        if (eng.Pending is not AbilityTargetsRequest ask) throw new Exception($"ability #{a.Index} asked for no target ({eng.Pending?.GetType().Name})");
        if (!ask.Options.Any(o => o.Id == yes)) throw new Exception($"ability #{a.Index}: a creature that fits is not offered as its target");
        if (ask.Options.Any(o => o.Id == no)) throw new Exception($"ability #{a.Index}: a creature that doesn't fit is offered as its target");
        int log = eng.Log.Count;
        WardTests.Ok(eng.SubmitDecision(new AbilityTargetsResponse(ask.RequestId, 0, ImmutableArray.Create(new Target(TargetType.Permanent, yes)))));
        for (int i = 0; i < 6 && eng.Pending is not PriorityActionRequest; i++)
            WardTests.Ok(eng.SubmitDecision(eng.Pending switch
            {
                AbilityCostChoiceRequest q => new AbilityCostChoiceResponse(q.RequestId, 0, 0),
                AbilityManaPaymentRequest q => new AbilityManaPaymentResponse(q.RequestId, 0, 0),
                ManaSourcesRequest q => new ManaSourcesResponse(q.RequestId, 0, q.Suggested),
                var q => throw new Exception($"ability #{a.Index}: {q?.GetType().Name} while paying"),
            }));
        TestHelpers.ResolveAll(eng);
        var end = eng.Log.Skip(log).OfType<SpellResolvedEvent>().FirstOrDefault() ?? throw new Exception($"ability #{a.Index} never resolved");
        if (end.Outcome == SpellOutcome.Fizzle) throw new Exception($"ability #{a.Index}: its target no longer fits as it resolves");
        FuzzTests.ValidateState(eng);
    }
}
