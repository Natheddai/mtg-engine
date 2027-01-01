using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>check-card's stage for two or three effects in one ability (D132): the spell is cast, the ability used, or the trigger made, once, on a board with what each effect is about, and then
/// every effect of the list is looked for by itself: what happened to the target, to the permanent, to each player. One effect that didn't happen fails the card.</summary>
internal static class CheckComposed
{
    internal sealed record Use(string Place, int Index, ImmutableArray<AbilityEffect> Effects, string? Target);
    private static readonly string[] Words = { "target", "self", "triggerObject", "you", "eachOpponent", "eachPlayer", "group" };
    private static readonly CardEffect[] Known = { CardEffect.AddCounters, CardEffect.AddMana, CardEffect.Attach, CardEffect.CounterTargetSpell, CardEffect.CreateToken, CardEffect.DamageAny, CardEffect.DestroyTargetCreature, CardEffect.Discard,
        CardEffect.DrawCards, CardEffect.GainLife, CardEffect.GrantKeyword, CardEffect.LoseLife, CardEffect.MoveZoneTo, CardEffect.Pump, CardEffect.Scry, CardEffect.TapTarget, CardEffect.UntapTarget, CardEffect.DestroyGroup, CardEffect.UntapGroup, CardEffect.Proliferate };
    private static bool Link(AbilityEffect e) => e.Word == ZoneReturnWords.MovedByPreviousEffect; // the return of an exile "until": said by the exile
    private static bool Listed(IReadOnlyList<AbilityEffect> l) => l.Count(e => !Link(e)) >= 2 && l.All(e => Link(e) || Known.Contains(e.Effect) && (Words.Contains(e.Word) || e.Word == ZoneReturnWords.ExileUntil || e.Effect == CardEffect.Proliferate)
        && !e.Optional && !e.IfYouDid && !e.IfYouDidNot && e.If == null && e.Unless == null && e.DamageSource == null && !e.UpToOne && (e.Effect != CardEffect.AddMana || e.Color != null) && !(e.Word == "you" && e.Effect == CardEffect.GrantKeyword));

    internal static bool Applies(ActivatedDef a) => !a.IsManaAbility && a.Modal == null && Listed(a.Effects) && (a.TargetsRequired == 0 || a.Primary.Word == "target");
    internal static bool Spell(CardDefinition def) => def.SpellEffects is { } l && Listed(l) && def.Modal == null && def is { TargetsRequired: 1, AnyNumberOfTargets: false } && l.Any(e => e.Word == "target");
    internal static IEnumerable<Use> Uses(CardDefinition def)
    {
        if (def.SpellEffects is { } sl && Listed(sl) && def.Modal == null && (def.TargetsRequired == 0 || Spell(def)))
            yield return new("spell", 0, sl, def.TargetsRequired == 0 ? null : def.TargetQuality ?? "{\"mode\":\"target\",\"of\":\"" + (def.TargetType == "opponent" ? "player" : def.TargetType) + "\"}");
        foreach (var a in def.Activated ?? new List<ActivatedDef>())
            if (Applies(a)) yield return new("activated", a.Index, a.Effects.ToImmutableArray(), a.TargetsRequired == 0 ? null : a.Primary.TargetQuality ?? "{\"mode\":\"target\",\"of\":\"" + (a.Primary.TargetType == "opponent" ? "player" : a.Primary.TargetType) + "\"}");
        int i = 0;
        foreach (var t in def.Triggers ?? new List<TriggerDef>()) { if (t is { Effect: CardEffect.EffectList, Pump.List: { } l, DelayedUntilStep: null } && Listed(l) && (t.TargetSpec != null) == l.Any(e => e.TargetsRequired > 0)) yield return new("triggered", i, l, t.TargetSpec); i++; }
    }

    internal static string Run(CardDatabase db, CardDefinition def)
    {
        if (def.FrontFaceOf != null) return "";
        string said = "";
        foreach (var u in Uses(def))
            try { said += "; " + One(db, def, u); }
            catch (DescribedBoard.NotShown no) { said += $"; a list of effects ({u.Place}) not tried ({no.Message})"; }
        return said;
    }

    private static string One(CardDatabase db, CardDefinition def, Use u)
    {
        if (Describe.ListText(u.Effects, def.Name, db, u.Place == "triggered" ? u.Target : null, null) == null) throw new Exception($"{u.Place}: its list of effects has no text");
        string what = u.Place + " " + string.Join(", ", u.Effects.Where(e => !Link(e)).Select(e => e.Effect));
        var ab = u.Place == "activated" ? def.Activated!.First(a => a.Index == u.Index) : null;
        if (u.Place == "triggered" && def.Subtypes?.Contains("Aura") == true) throw new DescribedBoard.NotShown("an Aura enters on its host");
        var looks = new List<DescribedBoard.Look>(); var groups = new Dictionary<string, int>(); string? of = null; var apart = new List<(int At, string Word, string Group)>(); var words = new List<string>();
        JsonElement Sel(string s) { using var d = JsonDocument.Parse(s); return d.RootElement.Clone(); }
        bool Ok(DescribedBoard.Look l, bool target) => !u.Effects.Any(e => (target ? e.Word == "target" || e.Word == ZoneReturnWords.ExileUntil : e.Word == "group") && (e.Effect == CardEffect.TapTarget && l.State is not ("" or "blocking")
            || e.Effect == CardEffect.GrantKeyword && (e.Keywords ?? ImmutableArray.Create(e.Keyword!)).Any(k => l.KeywordList.Contains(k))));
        if (u.Target != null && Sel(u.Target) is var ts && (of = ts.GetProperty("of").GetString()) == "permanent")
        {
            var (fit, misses) = DescribedBoard.Find(ts, l => Ok(l, true));
            if (u.Effects.Any(e => e.Effect == CardEffect.UntapTarget && e.Word == "target") && fit.State == "" && DescribedBoard.Fits(fit with { State = "tapped" }, ts)) fit = fit with { State = "tapped" };
            looks.Add(fit); looks.AddRange(misses.Select(m => m.Look)); words.AddRange(misses.Select(m => m.Word));
        }
        foreach (var g in u.Effects.Where(e => e.Word == "group").Select(e => e.GroupSelector!).Distinct()) 
        {
            bool still = !(Sel(g).TryGetProperty("state", out _) || Sel(g).TryGetProperty("attacking", out _)), alone = u.Effects.All(e => e.Word is "you" or "eachOpponent" or "eachPlayer" or "" || e.Word == "group" && e.GroupSelector == g);
            var (fit, misses) = DescribedBoard.Find(Sel(g), l => (!still || l.State == "") && Ok(l, false));
            if (u.Effects.Any(e => e.Effect == CardEffect.UntapGroup && e.GroupSelector == g) && fit.State == "") fit = fit with { State = "tapped" };
            groups[g] = looks.Count; looks.Add(fit);
            if (alone) foreach (var m in misses) { apart.Add((looks.Count, m.Word, g)); looks.Add(m.Look); } // D133: only this group is touched, so these aren't
        }

        bool it = u.Effects.Any(e => e.Word == "triggerObject");
        var used = u.Place != "triggered" ? def : def with { Activated = null, Triggers = new List<TriggerDef> { new(TriggerEvent.EntersBattlefield, CardEffect.EffectList, TargetSpec: u.Target, Pump: def.Triggers![u.Index].Pump,
            Source: it ? Selectors.Parse(Sel("{\"of\":\"permanent\",\"controller\":\"you\",\"other\":true,\"types\":[\"Creature\"]}")) : null) } };
        var with = DescribedBoard.With(db, looks, used);
        bool on = ab != null && ab.Zone == "battlefield" || it;
        var (eng, me, ids) = DescribedBoard.Set(with, looks, def.Id, on ? Zone.Battlefield : u.Place == "triggered" ? Zone.Library : Zone.Hand, spare: true);
        if (u.Effects.Any(e => e.Effect == CardEffect.Proliferate)) eng.TestSetCounters(eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == "dt_mob"), 1);
        bool Mine(CardEffect e) => u.Effects.Any(x => x.Word == "self" && x.Effect == e);
        if (ab != null)
        {
            var k = ab.Costs;
            if (k.RemoveP1P1 > 0) eng.TestSetCounters(me, k.RemoveP1P1);
            if (k.RemoveNamed is { } rn) eng.TestSetCounters(me, rn.Count, rn.Name);
            if (k.Loyalty is int l) eng.TestSetCounters(me, Math.Max(0, -l) + 1, Planeswalkers.Counter);
            if (Mine(CardEffect.UntapTarget) && !k.Tap || k.Untap) eng.TestFact(new ObjectTappedEvent(0, me, true));
        }
        int Held() => eng.State.Players[0].Hand.Where(x => eng.State.Objects[x].DefinitionId == "dt_mob").DefaultIfEmpty(-1).First();
        while (eng.State.Players[0].Hand.Count(x => eng.State.Objects[x].DefinitionId == "dt_mob") < 3 && eng.State.Players[0].Library.Any(x => eng.State.Objects[x].DefinitionId == "dt_mob")) WardTests.Put(eng, 0, "dt_mob", Zone.Hand); // something to discard, and to cast
        int came = -1, under = -1;
        if (of == "spell")
        { // 701.6a: a spell of player 0's own is the one on the stack
            DescribedBoard.Start(eng, "spell", Held(), 0, out string? no); if (no != null) throw new DescribedBoard.NotShown(no);
            DescribedBoard.Pay(eng); under = eng.State.Stack.Last().StackId;
        }
        if (it) came = Held();
        var options = DescribedBoard.Start(eng, u.Place, it ? came : me, u.Index, out string? refused);
        if (refused != null && ab?.Costs.SacrificeSelector != null && refused.Contains("nothing to sacrifice", StringComparison.Ordinal)) throw new DescribedBoard.NotShown("nothing here its cost may sacrifice");
        if (refused != null) return ab?.IfCondV06 != null || ab?.IfControlsDef != null || ab?.IfControlsCommander == true ? what + " not tried (its condition)" : throw new Exception($"{what}: {refused}");
        if (u.Place == "triggered" && !it) me = eng.State.Battlefield.Where(x => eng.State.Objects[x].DefinitionId == def.Id).DefaultIfEmpty(me).Max();
        if (it) came = eng.State.Battlefield.Max();
        var aim = of switch { null => null, "permanent" => new Target(TargetType.Permanent, ids[0]), "spell" => new Target(TargetType.StackItem, under), _ => new Target(TargetType.Player, 1) };
        if (aim != null)
        {
            if (options is { } o)
            {
                if (!o.Any(x => x.Type == aim.Type && x.Id == aim.Id)) throw new Exception($"{what}: {(of == "permanent" ? looks[0].ToString() : aim.ToString())} fits and is not offered as its target");
                for (int i = 0; i < words.Count; i++) if (o.Any(x => x.Type == TargetType.Permanent && x.Id == ids[i + 1])) throw new Exception($"{what}: {looks[i + 1]} is offered as its target, but fails by '{words[i]}'");
                int q = eng.Pending!.RequestId; var t = ImmutableArray.Create(aim);
                WardTests.Ok(eng.SubmitDecision(eng.Pending is TargetSelectionRequest ? new TargetSelectionResponse(q, 0, t) : new AbilityTargetsResponse(q, 0, t)));
            }
            else if (eng.State.Stack.LastOrDefault() is not { Targets: { Length: 1 } one } || one[0] != aim) throw new Exception($"{what}: asked for no target, and its target isn't the one that fits ({eng.Pending?.GetType().Name})");
        }
        DescribedBoard.Pay(eng);
        if (u.Place == "triggered" && Mine(CardEffect.UntapTarget)) eng.TestFact(new ObjectTappedEvent(0, me, true));
        if (it && u.Effects.Any(e => e.Effect == CardEffect.UntapTarget && e.Word == "triggerObject")) eng.TestFact(new ObjectTappedEvent(0, came, true));
        if (eng.State.Stack.IsEmpty) throw new Exception($"{what}: nothing went on the stack");
        int sid = eng.State.Stack.Last().StackId, since = eng.Log.Count; var was = eng.State;
        for (int i = 0; i < 40 && eng.State.Stack.Any(s => s.StackId == sid); i++)
            if (eng.Pending is PriorityActionRequest p) WardTests.Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)));
            else TestHelpers.AutoHandleNonPriority(eng);
        for (int i = 0; i < 20 && eng.Pending is not (PriorityActionRequest or null); i++) TestHelpers.AutoHandleNonPriority(eng);
        var news = eng.Log.Skip(since).ToList();
        var end = news.OfType<SpellResolvedEvent>().LastOrDefault(x => x.StackId == sid) ?? throw new Exception($"{what}: never resolved");
        if (end.Outcome == SpellOutcome.Fizzle) throw new Exception($"{what}: its target no longer fits as it resolves");

        var did = new List<string>();
        foreach (var e in u.Effects.Where(e => !Link(e)))
        {
            bool counted = (e.Amount ?? e.PowerAmount ?? e.ToughnessAmount) != null; // a counted amount may be 0 here
            string? here = null;
            if (e.Effect == CardEffect.Attach) here = eng.State.Objects.TryGetValue(me, out var eq) && eq.AttachedTo?.Id == ids[0] ? "attached" : null;
            else if (e.Effect == CardEffect.CounterTargetSpell) here = eng.State.Stack.All(s => s.StackId != under) && news.OfType<SpellResolvedEvent>().Any(r => r.StackId == under && r.Outcome == SpellOutcome.Counter) ? "the spell countered" : null;
            else if (e.Effect == CardEffect.AddMana) here = news.OfType<ManaAddedEvent>().Any(m => m.PlayerIndex == 0 && m.Color == e.Color) ? "mana" : null;
            else if (e.Effect == CardEffect.CreateToken) here = news.OfType<TokenCreatedEvent>().Any(t => t.Token.DefinitionId == e.TokenId) ? "token made" : null;
            else if (e.Effect == CardEffect.Scry) here = news.OfType<LibraryScriedEvent>().Any(s => s.PlayerIndex == 0) ? "scried" : null;
            else if (e.Effect == CardEffect.Proliferate) here = news.OfType<CounterChangedEvent>().Any() ? "proliferated" : null;
            else if (e.Effect == CardEffect.DrawCards) here = counted || news.OfType<CardDrawnEvent>().Count(c => c.PlayerIndex == 0) >= e.Value ? "drew" : null;
            else if (e.Effect == CardEffect.Discard) here = news.OfType<ObjectMovedZoneEvent>().Count(m => m.FromZone == Zone.Hand && m.NewObject.Zone == Zone.Graveyard && m.NewObject.OwnerIndex == 0) >= e.Value ? "discarded" : null;
            else if (e.Word == "target" && of is "player" or "any" || e.Word is "you" or "eachOpponent" or "eachPlayer") here = "life"; // all of them together, below
            else
            {
                int about = e.Word switch { "self" => me, "triggerObject" => came, "group" => ids[groups[e.GroupSelector!]], _ => ids[0] };
                if (!was.Battlefield.Contains(about)) { did.Add("its own permanent had left"); continue; } // 400.7
                // 608.2c: what an earlier effect of the list did to it stands in the way of looking: a permanent it destroyed, and a counter or a bonus on top of damage that kills
                bool gone = !eng.State.Battlefield.Contains(about);
                here = e.Effect == CardEffect.AddCounters && e.CounterKind is not (null or "p1p1") ? news.OfType<CounterChangedEvent>().Any(c => c.ObjectId == about) ? "countered" : null
                    : gone && e.Effect is not (CardEffect.DestroyTargetCreature or CardEffect.DestroyGroup or CardEffect.MoveZoneTo or CardEffect.DamageAny) ? "then it died" : DescribedBoard.Did(was, eng, with, e, about);
            }
            if (here == null && !counted) throw new Exception($"{what}: {e.Effect} ({e.Word}) did nothing");
            did.Add(here ?? "counted nothing");
            foreach (var (at, word, g) in apart) if (e.Word == "group" && e.GroupSelector == g && DescribedBoard.Did(was, eng, with, e, ids[at]) is { } wrong) throw new Exception($"{what}: {looks[at]} was {wrong}, but fails by '{word}'");
        }
        // 119, 120.3a: each player's life, all the effects together
        foreach (int p in new[] { 0, 1 })
        {
            int sum = 0; bool counted = false;
            foreach (var e in u.Effects.Where(e => e.Effect is CardEffect.GainLife or CardEffect.LoseLife or CardEffect.DamageAny))
                if (e.Word == "you" && p == 0 || e.Word == "eachPlayer" || e.Word == "eachOpponent" && p == 1 || e.Word == "target" && of is "player" or "any" && p == 1) { sum += e.Effect == CardEffect.GainLife ? e.Value : -e.Value; counted |= e.Amount != null; }
            int now = eng.State.Players[p].Life - was.Players[p].Life;
            if (!counted && now != sum && !(now > sum && p == 0 && (def.Keywords?.Contains(Keywords.Lifelink) == true || u.Effects.Any(e => e.Keyword == Keywords.Lifelink)))) throw new Exception($"{what}: player {p}'s life changed by {now}, not {sum}");
        }
        FuzzTests.ValidateState(eng);
        return $"{what}: {string.Join(", ", did)}" + (words.Count == 0 ? "" : $", and one that fails by {string.Join(", ", words)} not offered");
    }
}
