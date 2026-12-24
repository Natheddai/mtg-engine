using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>check-card's stage for D99: a card that exiles from the top of the library is used with a land and then a spell on top, what it exiled is played (one card
/// is left where there are three), and its later damage is counted; a card that chooses a word is played once for each word.</summary>
internal static class CheckPlayFromExile
{
    private const string Land = "xp_land", Spell = "xp_spell", Big = "xp_big";
    private static readonly string Helpers = "{\"schemaVersion\":\"0.43\",\"cards\":[" + "{\"id\":\"xp_land\",\"oracleId\":\"xp_land\",\"name\":\"xp_land\",\"types\":[\"Land\"],\"text\":\"\"},"
        + string.Join(",", new[] { (Spell, "{1}", 1), (Big, "{0}", 4) }.Select(x => "{\"id\":\"" + x.Item1 + "\",\"oracleId\":\"" + x.Item1 + "\",\"name\":\"" + x.Item1 + "\",\"manaCost\":\"" + x.Item2 + "\",\"types\":[\"Creature\"],\"power\":" + x.Item3 + ",\"toughness\":" + x.Item3 + "}")) + "]}";
    private static bool Takes(IEnumerable<AbilityEffect>? list) => list?.Any(e => e.Effect == CardEffect.ExileTop) == true;
    private static IEnumerable<AbilityEffect> Of(TriggerDef t) => t.Pump == null ? Array.Empty<AbilityEffect>() : t.Pump.List is { } l ? l : new[] { t.Pump };

    internal static string Run(CardDatabase db, CardDefinition def)
    {
        var words = def.Replacements?.Select(r => r.ChooseWords).FirstOrDefault(w => w != null);
        var act = def.Activated?.FindIndex(a => Takes(a.Effects)) ?? -1;
        bool triggered = def.Triggers?.Any(t => Takes(Of(t))) == true, spell = def.IsSpell && Takes(def.SpellEffects);
        if (words == null && act < 0 && !triggered && !spell || def.FrontFaceOf != null) return "";
        var with = new CardDatabase(db.All.Concat(DslLoader.LoadFromJson(Helpers).All).Prepend(CheckModes.FuzzPlateau).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()));
        string said = "";
        foreach (string word in words?.ToArray() ?? new[] { "" })
        {
            int played = 0, left = 0, hits = 0; bool fired = false;
            foreach (string top in new[] { Land, Spell })
            {
                var eng = Board(with, def, word, top, act, spell);
                if (word != "" && !Def(eng, def).All(t => t.IfChosen == null || t.IfChosen == word)) throw new Exception($"{word}: an ability of another word exists");
                int from = eng.Log.Count, turn = eng.State.TurnNumber, me = 0;
                if (!Exiled(eng).Any()) // an upkeep, or a creature that leaves
                {
                    WardTests.Put(eng, 0, Big, Zone.Battlefield); Settle(eng); eng.TestMoveObject(eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == Big), Zone.Graveyard); Settle(eng);
                    Rig(eng, top);
                    for (int i = 0; i < 400 && !(eng.State.TurnNumber > turn && eng.State.ActivePlayer == me && AtMain(eng)); i++) Step(eng);
                }
                fired |= eng.Log.Skip(from).OfType<TriggerQueuedEvent>().Any(e => e.Trigger.DefinitionId == def.Id);
                var took = Exiled(eng).ToList();
                bool plays = took.Any(x => eng.State.PlayPermissions?.Any(p => p.ObjectId == x && p.Play) == true);
                foreach (int card in plays ? took.Take(Math.Max(1, took.Count - 1)).ToList() : new List<int>())
                {
                    if (!AtMain(eng)) throw new Exception("play from exile: no main phase to play it in");
                    bool land = eng.State.Objects[card].DefinitionId == Land;
                    eng.TestFact(new ManaAddedEvent(0, me, ManaColor.Colorless, 1));
                    if (land) TestHelpers.PlayLand(eng, me, card); else TestHelpers.Cast(eng, me, card);
                    Settle(eng); played++;
                    if (eng.State.Exile.Contains(card) || !eng.State.Battlefield.Any(x => eng.State.Objects[x].DefinitionId == (land ? Land : Spell))) throw new Exception($"play from exile: the exiled {(land ? "land" : "spell")} is not on the battlefield");
                }
                left += took.Count(x => eng.State.Exile.Contains(x));
                if (def.Triggers?.SelectMany(Of).FirstOrDefault(e => e.Effect == CardEffect.DelayedDamage) is { } later && later.Value is int each)
                {
                    int life = eng.State.Players[1].Life, still = took.Count(x => eng.State.Exile.Contains(x));
                    if (still == 0) throw new Exception("play from exile: no card left for the later damage to count");
                    for (int i = 0; i < 400 && !(eng.State.ActivePlayer == me && eng.State.Step == TurnStep.End && eng.Pending is PriorityActionRequest); i++) Step(eng);
                    if (eng.State.PlayPermissions?.Any(p => took.Contains(p.ObjectId)) == true) throw new Exception("play from exile: still playable in the end step");
                    Settle(eng); hits = life - eng.State.Players[1].Life;
                    if (hits != still * each) throw new Exception($"play from exile: {hits} damage for {still} cards, expected {still * each}");
                }
                CostModifierTests.Finish(eng);
            }
            if (word != "" && !fired) throw new Exception($"{word}: its ability never triggered");
            said += (word == "" ? "" : $"; {word}: its ability only") + (played + left == 0 ? "" : $"; {played} exiled cards played, {left} left") + (hits > 0 ? $", {hits} damage for them" : "");
        }
        return said;
    }

    private static IEnumerable<TriggerDef> Def(GameEngine eng, CardDefinition def) => eng.State.Battlefield.Select(x => eng.State.Objects[x]).Where(o => o.DefinitionId == def.Id).SelectMany(o => EffectHooks.EffectiveTriggers(o, eng.State, eng.Cards));
    private static IEnumerable<int> Exiled(GameEngine eng) => eng.State.Exile.Where(x => eng.State.Objects[x].DefinitionId is Land or Spell);
    private static bool AtMain(GameEngine eng) => eng.State.Step == TurnStep.Main1 && eng.State.Stack.IsEmpty && eng.Pending is PriorityActionRequest { PlayerIndex: 0 };
    private static void Step(GameEngine eng)
    {
        if (eng.Pending is PriorityActionRequest p) WardTests.Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)));
        else { bool was = TestHelpers.AutoAnswerTriggerTargets; TestHelpers.AutoAnswerTriggerTargets = true; try { TestHelpers.AutoHandleNonPriority(eng); TestHelpers.AutoHandleCombat(eng); } finally { TestHelpers.AutoAnswerTriggerTargets = was; } }
    }
    private static void Settle(GameEngine eng) { for (int i = 0; i < 100 && !(eng.Pending is PriorityActionRequest && eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty); i++) Step(eng); }
    /// <summary>The library: <paramref name="top"/>, the other helper, then more spells; two creatures of power 4 to be counted, so that three cards may go.</summary>
    private static void Rig(GameEngine eng, string top)
    {
        var lib = eng.State.Players[0].Library; int One(string id, int skip = 0) => lib.Where(x => eng.State.Objects[x].DefinitionId == id).Skip(skip).First();
        var first = new[] { One(top), One(top == Land ? Spell : Land), One(Spell, 2) };
        eng.TestFact(new LibraryShuffledEvent(0, 0, first.Concat(lib.Except(first)).ToImmutableArray(), eng.State.Rng.S)); Settle(eng);
    }
    private static GameEngine Board(CardDatabase db, CardDefinition def, string word, string top, int act, bool spell)
    {
        var eng = WardTests.BoardOn(db, 9930, new[] { 0, 0 }, new[] { (0, Big), (0, Big) }, new[] { def.Id, Land, Spell, Spell, Big });
        WardTests.PassTo(eng, 0); Rig(eng, top);
        void Rich() { foreach (var c in new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green, ManaColor.Colorless }) eng.TestFact(new ManaAddedEvent(0, 0, c, 6)); }
        if (spell) { int h = WardTests.Put(eng, 0, def.Id, Zone.Hand); Rich(); TestHelpers.Cast(eng, 0, h); Settle(eng); return eng; }
        string? want = TestHelpers.EntryWant; TestHelpers.EntryWant = word == "" ? null : word;
        try { eng.TestMoveObject(eng.State.Players[0].Library.First(x => eng.State.Objects[x].DefinitionId == def.Id), Zone.Battlefield); Settle(eng); } // not WardTests.Put: the entry may wait for a choice
        finally { TestHelpers.EntryWant = want; }
        if (act < 0) return eng;
        int src = eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == def.Id);
        eng.TestFact(new ObjectTappedEvent(0, src, false)); Rich(); int stack = eng.Log.Count;
        WardTests.Ok(ActivatedAbilityTests.Act(eng, 0, src, act)); Settle(eng);
        if (!eng.Log.Skip(stack).OfType<ObjectMovedZoneEvent>().Any(m => m.NewObject.Zone == Zone.Exile)) throw new Exception("play from exile: the ability exiled nothing");
        return eng;
    }
}
