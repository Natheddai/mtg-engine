using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>check-card for a card with modes or a gift (D95): it is cast or activated once for each mode, and once with and once without the gift promised.
/// Every mode must be choosable, resolve, and change something.</summary>
internal static class CheckModes
{
    internal static bool Applies(CardDefinition def) => def.Modal != null || def.GiftsCard || def.Activated?.Any(a => a.Modal != null) == true;

    /// <summary>The card with each modal ability read as its first mode, for the card's ordinary smoke test.</summary>
    internal static CardDefinition FirstModes(CardDefinition def) => def with { Activated = def.Activated!.Select(a => a.Modal is { } m ? m.Modes[0].Ability! : a).ToList() };

    private const string Helpers = "{\"schemaVersion\":\"0.42\",\"cards\":[{\"id\":\"cm_rock\",\"oracleId\":\"cm_rock\",\"name\":\"cm_rock\",\"manaCost\":\"{0}\",\"types\":[\"Artifact\"]},"
        + "{\"id\":\"cm_shrine\",\"oracleId\":\"cm_shrine\",\"name\":\"cm_shrine\",\"manaCost\":\"{0}\",\"types\":[\"Enchantment\"]},"
        + "{\"id\":\"cm_bear\",\"oracleId\":\"cm_bear\",\"name\":\"cm_bear\",\"manaCost\":\"{0}\",\"types\":[\"Creature\"],\"power\":3,\"toughness\":3}]}";

    internal static string Run(CardDatabase db, CardDefinition def)
    {
        var all = new[] { FuzzPlateau }.Concat(DslLoader.LoadFromJson(Helpers).All).Concat(db.All).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last());
        var with = new CardDatabase(all);
        int runs = 0;
        void Play(int ability, int[]? modes, int? gift)
        {
            string what = (modes == null ? "" : $"mode {string.Join("+", modes.Select(m => m + 1))}") + (gift != null ? " gift promised" : "");
            var eng = WardTests.BoardOn(with, 9300, new[] { 1, 1 }, new[] { (0, "cm_bear"), (0, "cm_rock"), (0, "cm_shrine"), (1, "cm_bear"), (1, "cm_rock"), (1, "cm_shrine") }, new[] { def.Id, "cm_bear" });
            WardTests.Put(eng, 1, "cm_bear", Zone.Graveyard);
            int src = WardTests.Put(eng, 0, def.Id, ability < 0 ? Zone.Hand : Zone.Battlefield);
            WardTests.PassTo(eng, 0);
            foreach (var c in new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green, ManaColor.Colorless }) eng.TestFact(new ManaAddedEvent(0, 0, c, 12));
            if (ability >= 0)
            {
                if (def.Activated!.FirstOrDefault(a => a.Keyword == "equip") is { } eq) { ModesTests.Say(eng, ModesTests.Start(eng, 0, src, eq.Index), null, null); TestHelpers.ResolveAll(eng); WardTests.PassTo(eng, 0); }
                if (def.Activated![ability].Costs.RemoveNamed is { } rn) eng.TestSetCounters(src, rn.Count, rn.Name);
            }
            ModesTests.Say(eng, ModesTests.Start(eng, 0, src, ability), modes, gift);
            var top = eng.State.Stack.LastOrDefault() ?? throw new Exception($"{what}: nothing on the stack");
            int from = eng.Log.Count;
            TestHelpers.ResolveAll(eng);
            var after = eng.Log.Skip(from).ToList();
            if (!after.OfType<SpellResolvedEvent>().Any(e => e.StackId == top.StackId && e.Outcome != SpellOutcome.Fizzle)) throw new Exception($"{what}: did not resolve");
            if (!after.Any(e => e is ContinuousCreatedEvent or ReplacementCreatedEvent or LifeChangedEvent or DamageDealtEvent or CardDrawnEvent or CounterChangedEvent or TokenCreatedEvent or ObjectTappedEvent or PlayerHexproofEvent
                || e is ObjectMovedZoneEvent m && m.FromZone != Zone.Stack)) throw new Exception($"{what}: resolved and changed nothing");
            if (gift != null && !after.OfType<CardDrawnEvent>().Any(e => e.PlayerIndex == gift)) throw new Exception($"{what}: the promised player drew no card");
            CostModifierTests.Finish(eng);
            runs++;
        }
        foreach (int? gift in def.GiftsCard ? new int?[] { null, 1 } : new int?[] { null })
            if (def.Modal is { } sm)
            {
                for (int i = 0; i < sm.Modes.Length; i++) Play(-1, Enumerable.Range(i, sm.Least).Select(x => x % sm.Modes.Length).ToArray(), gift);
                if (sm.Most > sm.Least) Play(-1, Enumerable.Range(0, sm.Most).ToArray(), gift);
            }
            else if (def.GiftsCard) Play(-1, null, gift);
        foreach (var a in def.Activated ?? new List<ActivatedDef>())
            if (a.Modal is { } am) for (int i = 0; i < am.Modes.Length; i++) Play(a.Index, new[] { i }, null);
        return $"; {runs} ways to choose played";
    }
    private static readonly CardDefinition FuzzPlateau = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.42\",\"cards\":[{\"id\":\"plateau\",\"oracleId\":\"plateau\",\"name\":\"Plateau\",\"types\":[\"Land\"],\"subtypes\":[\"Mountain\",\"Plains\"]}]}").All.First();
}
