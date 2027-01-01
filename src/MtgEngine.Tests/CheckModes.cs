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
    internal static bool Applies(CardDefinition def) => def.Modal != null || def.GiftsCard || def.OverloadCost != null || def.IsSpell && def.Cost is { X: > 0 } || def.Activated?.Any(a => a.Costs.Mana is { X: > 0 }) == true || def.Activated?.Any(a => a.Modal != null) == true;

    /// <summary>The card with each modal ability read as its first mode, for the card's ordinary smoke test.</summary>
    internal static CardDefinition FirstModes(CardDefinition def) => def with { Activated = (def.Activated ?? new List<ActivatedDef>()).Select(a => a.Modal is { } m ? m.Modes[0].Ability! : a).Select(WithoutX).ToList() };
    /// <summary>D96: an ability with {X} read as the same one at X = 2, for the ordinary smoke test (Play below asks for X).</summary>
    private static ActivatedDef WithoutX(ActivatedDef a)
    {
        if (a.Costs.Mana is not { X: > 0 } m) return a;
        static bool X(ComputedAmount? c) => c?.Kind == "x";
        return a with { Costs = a.Costs with { Mana = m with { X = 0, Generic = m.Generic + 2 * m.X } }, Effects = a.Effects.Select(e => e with { Value = X(e.Amount) ? Amounts.OfX(e.Amount!, 2) : e.Value, Amount = X(e.Amount) ? null : e.Amount,
            Power = X(e.PowerAmount) ? Amounts.OfX(e.PowerAmount!, 2) : e.Power, PowerAmount = X(e.PowerAmount) ? null : e.PowerAmount, Toughness = X(e.ToughnessAmount) ? Amounts.OfX(e.ToughnessAmount!, 2) : e.Toughness, ToughnessAmount = X(e.ToughnessAmount) ? null : e.ToughnessAmount }).ToList() };
    }

    /// <summary>D134: one permanent for what each of the mode's effects describes: its target, and each group.</summary>
    private static IEnumerable<DescribedBoard.Look> Looks(CardDefinition mode)
    {
        var said = (mode.SpellEffects ?? ImmutableArray<AbilityEffect>.Empty).Where(e => e.Word == "group" && e.GroupSelector != null).Select(e => e.GroupSelector!).ToList();
        if (mode is { SpellTargetWord: "targetPermanent", TargetQuality: { } q }) said.Insert(0, q);
        foreach (string s in said.Distinct())
        {
            using var d = System.Text.Json.JsonDocument.Parse(s);
            DescribedBoard.Look? fit = null;
            try { fit = DescribedBoard.Find(d.RootElement, l => mode.SpellEffects!.Value.All(e => e.Effect != CardEffect.TapTarget || l.State == "")).Fit; } catch (DescribedBoard.NotShown) { }
            if (fit != null) yield return fit;
        }
    }

    internal const string Helpers = "{\"schemaVersion\":\"0.43\",\"cards\":[{\"id\":\"cm_rock\",\"oracleId\":\"cm_rock\",\"name\":\"cm_rock\",\"manaCost\":\"{0}\",\"types\":[\"Artifact\"]},"
        + "{\"id\":\"cm_shrine\",\"oracleId\":\"cm_shrine\",\"name\":\"cm_shrine\",\"manaCost\":\"{0}\",\"types\":[\"Enchantment\"]},"
        + "{\"id\":\"cm_bear\",\"oracleId\":\"cm_bear\",\"name\":\"cm_bear\",\"manaCost\":\"{0}\",\"types\":[\"Creature\"],\"power\":3,\"toughness\":3},"
        + "{\"id\":\"cm_basic\",\"oracleId\":\"cm_basic\",\"name\":\"cm_basic\",\"types\":[\"Land\"],\"supertypes\":[\"Basic\"],\"subtypes\":[\"Forest\",\"Island\",\"Mountain\",\"Plains\",\"Swamp\"]}]}";

    internal static string Run(CardDatabase db, CardDefinition def)
    {
        var all = new[] { FuzzPlateau }.Concat(DslLoader.LoadFromJson(Helpers).All).Concat(db.All).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last());
        var with = new CardDatabase(all);
        int runs = 0;
        void Play(int ability, int[]? modes, int? gift, int x = 0)
        {
            ModesTests.SayX = x;
            string what = (x > 0 ? $"X = {x} " : "") + (modes == null ? "" : $"mode {string.Join("+", modes.Select(m => m + 1))}") + (gift != null ? " gift promised" : "");
            var chosen = ability < 0 && def.Modal is { } all && modes != null ? modes.Select(m => all.Modes[m].Spell!).ToList() : new List<CardDefinition>();
            var looks = chosen.SelectMany(Looks).ToList(); GameEngine eng; int src; // D134: something for each described target and group of these modes
            var board = looks.Count == 0 ? with : DescribedBoard.With(with, looks);
            if (looks.Any(l => l.State is "attacking" or "blocking")) (eng, src, _) = DescribedBoard.Set(board, looks, def.Id, Zone.Hand);
            else
            {
                eng = WardTests.BoardOn(board, 9300, new[] { 1, 1 }, new[] { (0, "cm_bear"), (0, "cm_rock"), (0, "cm_shrine"), (1, "cm_bear"), (1, "cm_rock"), (1, "cm_shrine") }.Concat(looks.Select((l, i) => (l.Seat, "dt_" + i)).Where((_, i) => !looks[i].Token)).ToArray(), chosen.Any(c => c.SpellEffects?.Any(e => e.Effect == CardEffect.Search) == true) ? new[] { def.Id, "cm_bear", "cm_basic" } : new[] { def.Id, "cm_bear" });
                for (int i = 0; i < looks.Count; i++)
                    if (looks[i].Token) eng.TestFact(new TokenCreatedEvent(0, new GameObject(eng.State.NextObjectId, "dt_" + i, looks[i].Seat, looks[i].Seat, Zone.Battlefield, false, 0, 0, eng.State.TurnNumber) { IsToken = true }, "setup", null));
                WardTests.Put(eng, 1, "cm_bear", Zone.Graveyard);
                src = WardTests.Put(eng, 0, def.Id, ability < 0 ? Zone.Hand : Zone.Battlefield);
                WardTests.PassTo(eng, 0);
                for (int i = 0; i < looks.Count; i++) if (looks[i].State == "tapped") eng.TestFact(new ObjectTappedEvent(0, eng.State.Battlefield.First(b => eng.State.Objects[b].DefinitionId == "dt_" + i), true));
                if (chosen.Any(c => c.SpellEffects is { } l && l.Any(e => e.Effect == CardEffect.Proliferate))) eng.TestSetCounters(eng.State.Battlefield.First(b => eng.State.Objects[b].DefinitionId == "cm_bear"), 1);
                if (chosen.Any(c => c.TargetType == "spell")) { eng.TestFact(new ManaAddedEvent(0, 0, ManaColor.Colorless, 1)); ModesTests.Say(eng, ModesTests.Start(eng, 0, WardTests.Put(eng, 0, "cm_bear", Zone.Hand), -1), null, null); } // 701.6a: a spell to counter
            }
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
            if (!after.Any(e => e is ContinuousCreatedEvent or ReplacementCreatedEvent or LifeChangedEvent or DamageDealtEvent or CardDrawnEvent or CounterChangedEvent or TokenCreatedEvent or ObjectTappedEvent or PlayerHexproofEvent or CardsRevealedEvent or LibraryShuffledEvent or DecisionLoggedEvent { Request: ScryRequest }
                || e is ObjectMovedZoneEvent m && (m.FromZone != Zone.Stack || m.NewObject.DefinitionId != def.Id))) throw new Exception($"{what}: resolved and changed nothing");
            if (gift != null && !after.OfType<CardDrawnEvent>().Any(e => e.PlayerIndex == gift)) throw new Exception($"{what}: the promised player drew no card");
            CostModifierTests.Finish(eng);
            runs++;
        }
        // D96: a cost with {X} is paid with X = 2, and with X = 5 when the card asks how large X is
        int[] Xs(ManaCost? cost, IEnumerable<AbilityEffect> effects) => cost is not { X: > 0 } ? new[] { 0 } : effects.Any(e => e.Take?.OrBattlefield != null || e.If?.Left?.Kind == "x") ? new[] { 2, 5 } : new[] { 2 };
        foreach (int? gift in def.GiftsCard ? new int?[] { null, 1 } : new int?[] { null })
            foreach (int x in Xs(def.Cost, def.SpellEffects ?? ImmutableArray<AbilityEffect>.Empty))
                if (def.Modal is { } sm)
                {
                    for (int i = 0; i < sm.Modes.Length; i++) Play(-1, Enumerable.Range(i, sm.Least).Select(m => m % sm.Modes.Length).ToArray(), gift, x);
                    if (sm.Most > sm.Least) Play(-1, Enumerable.Range(0, sm.Most).ToArray(), gift, x);
                }
                else if (def.GiftsCard || def.OverloadCost != null || def.IsSpell && x > 0) Play(-1, null, gift, x);
        foreach (var a in def.Activated ?? new List<ActivatedDef>())
            if (a.Modal is { } am) for (int i = 0; i < am.Modes.Length; i++) Play(a.Index, new[] { i }, null, Xs(am.Modes[i].Ability!.Costs.Mana, am.Modes[i].Ability!.Effects)[0]);
            else if (a.Costs.Mana is { X: > 0 }) foreach (int x in Xs(a.Costs.Mana, a.Effects)) Play(a.Index, null, null, x);
        string each = def.Modal is { } md ? string.Concat(md.Modes.Where(m => m.Spell != null).Select(m => CheckDescribed.Run(db, m.Spell!) + CheckComposed.Run(db, m.Spell!))) : ""; // D134: each mode as the spell it is alone, and what it does to whom
        return $"; {runs} ways to choose played" + each;
    }
    /// <summary>D97: a spell with convoke or improvise is cast twice, with mana only and with as many permanents as it can use; one with {X} at X = 2. The first time nothing is
    /// tapped; the second time the cost and what was tapped agree.</summary>
    internal static string RunConvoke(CardDatabase db, CardDefinition def)
    {
        if (GameEngine.TapRuleOf(def) is not { } rule) return "";
        const string C5 = "WUBRG";
        string Helper(int i) => "{\"id\":\"cv_" + i + "\",\"oracleId\":\"cv_" + i + "\",\"name\":\"cv_" + i + "\",\"manaCost\":\"" + (rule.ForColour && i < 5 ? "{" + C5[i] + "}" : "{0}") + "\",\"types\":[\"Artifact\",\"Creature\"],\"power\":1,\"toughness\":1}";
        var with = new CardDatabase(DslLoader.LoadFromJson(Helpers).All.Concat(DslLoader.LoadFromJson("{\"schemaVersion\":\"0.43\",\"cards\":[" + string.Join(",", Enumerable.Range(0, 6).Select(Helper)) + "]}").All).Append(FuzzPlateau).Concat(db.All)
            .GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()));
        var (said, beside) = DescribedBoard.Beside(with, def); with = said; // D127
        if (CheckDescribed.Spell(def) && beside.Length == 0) return "; convoke not tried (its target is in combat or a token)";
        int most = 0; int[]? first = def.Modal is { } md && md.Modes[0].Spell?.TargetType == "spell" ? new[] { md.Modes.Select((m, i) => (m, i)).First(x => x.m.Spell!.TargetType != "spell").i } : null; // no spell to counter here
        foreach (bool taps in new[] { false, true })
        {
            ModesTests.SayX = 2; ManaSourcesBot.MostTaps = taps;
            try
            {
                var eng = WardTests.BoardOn(with, 9310, new[] { 1, 1 }, Enumerable.Range(0, 24).Select(i => (0, "cv_" + i % 6)).Concat(new[] { (1, "cm_bear"), (1, "cm_rock"), (1, "cm_shrine") }).Concat(beside).ToArray(), new[] { def.Id, "cm_bear" });
                int src = WardTests.Put(eng, 0, def.Id, Zone.Hand);
                WardTests.PassTo(eng, 0);
                foreach (var c in new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green, ManaColor.Colorless }) eng.TestFact(new ManaAddedEvent(0, 0, c, 12));
                int from = eng.Log.Count;
                ModesTests.Say(eng, ModesTests.Start(eng, 0, src, -1), first, null);
                var cast = eng.Log.Skip(from).ToList();
                int tapped = cast.OfType<ObjectTappedEvent>().Count(e => e.Tapped);
                var asked = cast.OfType<DecisionLoggedEvent>().Select(e => e.Request).OfType<ManaSourcesRequest>().FirstOrDefault() ?? throw new Exception("convoke: never asked which permanents to tap");
                if (tapped != (taps ? cast.OfType<DecisionLoggedEvent>().Select(e => e.Response).OfType<ManaSourcesResponse>().First().Convoke!.Value.Length : 0) || taps && tapped == 0) throw new Exception($"convoke: {tapped} permanents tapped for {asked.Cost}");
                if (!cast.OfType<SpellCastEvent>().Any(e => e.DefinitionId == def.Id)) throw new Exception("convoke: not cast");
                most = Math.Max(most, tapped);
                TestHelpers.ResolveAll(eng);
                CostModifierTests.Finish(eng);
            }
            finally { ManaSourcesBot.MostTaps = false; }
        }
        return $"; cast with mana only and with {most} permanents tapped";
    }

    internal static readonly CardDefinition FuzzPlateau = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.43\",\"cards\":[{\"id\":\"plateau\",\"oracleId\":\"plateau\",\"name\":\"Plateau\",\"types\":[\"Land\"],\"subtypes\":[\"Mountain\",\"Plains\"]}]}").All.First();
}
