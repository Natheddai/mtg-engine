using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>check-card's stage for D100: a card that lets you cast a spell while it resolves is played twice, the free cast taken once and declined once. A spell or an activated
/// ability is used; an Equipment's (or a creature's own) damage trigger gets there by an unblocked attack.</summary>
internal static class CheckCastFree
{
    private const string Big = "xc_big";
    private static readonly string[] Free = { "xc_one", "xc_two", "xc_spell" };
    private static string Card(string id, string cost, string type, string more) => "{\"id\":\"" + id + "\",\"oracleId\":\"" + id + "\",\"name\":\"" + id + "\",\"manaCost\":\"" + cost + "\",\"types\":[\"" + type + "\"]," + more + "}";
    private static readonly string Helpers = "{\"schemaVersion\":\"0.44\",\"cards\":[" + string.Join(",", Card(Big, "{6}", "Creature", "\"power\":4,\"toughness\":4,\"abilities\":[]"), Card(Free[0], "{1}", "Creature", "\"power\":1,\"toughness\":1,\"abilities\":[]"),
        Card(Free[1], "{2}", "Artifact", "\"abilities\":[]"), Card(Free[2], "{1}", "Sorcery", "\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"gainLife\",\"amount\":1,\"target\":{\"of\":\"player\",\"controller\":\"you\"}}]}")) + "]}";
    private static bool Casts(IEnumerable<AbilityEffect>? list) => list?.Any(e => e.Effect == CardEffect.CastFree) == true;
    private static IEnumerable<AbilityEffect> Of(TriggerDef t) => t.Pump == null ? Array.Empty<AbilityEffect>() : t.Pump.List is { } l ? l : new[] { t.Pump };

    internal static string Run(CardDatabase db, CardDefinition def)
    {
        bool spell = def.IsSpell && Casts(def.SpellEffects), triggered = def.Triggers?.Any(t => Casts(Of(t))) == true;
        int act = def.Activated?.FindIndex(a => Casts(a.Effects)) ?? -1;
        if (!spell && !triggered && act < 0 || def.FrontFaceOf != null) return "";
        var with = new CardDatabase(db.All.Concat(DslLoader.LoadFromJson(Helpers).All).Prepend(CheckModes.FuzzPlateau).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()));
        string offers = "";
        foreach (bool take in new[] { true, false })
        {
            var eng = WardTests.BoardOn(with, 9940, new[] { 0, 0 }, new[] { (0, Big), (0, Big) }, new[] { def.Id }.Concat(Free).ToArray());
            WardTests.PassTo(eng, 0);
            foreach (string id in Free) WardTests.Put(eng, 0, id, Zone.Hand);
            void Rich() { foreach (var c in new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green, ManaColor.Colorless }) eng.TestFact(new ManaAddedEvent(0, 0, c, 6)); }
            if (spell) { int h = WardTests.Put(eng, 0, def.Id, Zone.Hand); Rich(); TestHelpers.Cast(eng, 0, h); }
            else
            {
                eng.TestMoveObject(eng.State.Players[0].Library.Concat(eng.State.Players[0].Hand).First(x => eng.State.Objects[x].DefinitionId == def.Id), Zone.Battlefield);
                int src = On(eng, def.Id), big = On(eng, Big); Rich();
                if (act >= 0) { if (def.IsCreature && def.Activated![act].Costs.Tap) { ActivatedAbilityTests.NextMain(eng, 1); ActivatedAbilityTests.NextMain(eng, 0); Rich(); WardTests.PassTo(eng, 0); } eng.TestFact(new ObjectTappedEvent(0, src, false)); WardTests.Ok(ActivatedAbilityTests.Act(eng, 0, src, act)); }
                else if (def.Activated?.FindIndex(a => a.Effects.Any(e => e.Effect == CardEffect.Attach)) is int equip and >= 0) WardTests.Ok(ActivatedAbilityTests.Act(eng, 0, src, equip));
            }
            for (int i = 0; i < 400 && eng.Pending is not FreeCastRequest && !eng.State.IsGameOver; i++) Step(eng, def.Id);
            if (eng.Pending is not FreeCastRequest f) return "; its free cast was never reached here, play it by hand"; // a trigger this stage doesn't know how to cause
            offers = string.Join(", ", f.Options.Select(o => $"{o.DefinitionId}"));
            int at = f.Options.ToList().FindIndex(o => Free.Contains(o.DefinitionId)), log = eng.Log.Count;
            if (at < 0) return "; its free cast offers none of the helper cards, play it by hand";
            string id2 = f.Options[at].DefinitionId; int card = f.Options[at].CardObjectId;
            WardTests.Ok(eng.SubmitDecision(new FreeCastResponse(f.RequestId, 0, take ? at : null)));
            for (int i = 0; i < 20 && eng.StagedCastIsFree; i++) if (!CastFreeTests.Step(eng)) break;
            for (int i = 0; i < 100 && !(eng.Pending is PriorityActionRequest && eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty); i++) Step(eng, def.Id);
            int made = eng.Log.Skip(log).OfType<SpellCastEvent>().Count(e => e.DefinitionId == id2 && e.Controller == 0);
            bool hand = eng.State.Players[0].Hand.Contains(card);
            if (made != (take ? 1 : 0) || hand == take) throw new Exception($"free cast {(take ? "taken" : "declined")}: {made} casts, the card {(hand ? "still" : "no longer")} in hand");
            CostModifierTests.Finish(eng);
        }
        return $"; a free cast taken once and declined once (offered {offers})";
    }

    private static int On(GameEngine eng, string id) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id);
    private static void Step(GameEngine eng, string def)
    {
        switch (eng.Pending)
        {
            case PriorityActionRequest p: WardTests.Ok(eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass))); break;
            case AbilityTargetsRequest t when t.Options.Any(o => o.Type == TargetType.Permanent): WardTests.Ok(eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, t.PlayerIndex, ImmutableArray.Create(t.Options.Where(o => o.Type == TargetType.Permanent).Select(o => new Target(o.Type, o.Id)).First())))); break;
            case DeclareAttackersRequest d: // the one that wears it, or the card itself
                var able = d.LegalAttackers.Select(a => a.CreatureId).ToList(); int src = eng.State.Battlefield.FirstOrDefault(x => eng.State.Objects[x].DefinitionId == def, -1);
                int? who = able.Cast<int?>().FirstOrDefault(x => x == src || src >= 0 && eng.State.Objects[src].AttachedTo is { Type: TargetType.Permanent } h && h.Id == x);
                WardTests.Ok(eng.SubmitDecision(new DeclareAttackersResponse(d.RequestId, d.PlayerIndex, d.PlayerIndex == 0 && who is int w ? ImmutableArray.Create(new AttackAssignment(w, 1)) : ImmutableArray<AttackAssignment>.Empty))); break;
            case DeclareBlockersRequest b: WardTests.Ok(eng.SubmitDecision(new DeclareBlockersResponse(b.RequestId, b.PlayerIndex, ImmutableArray<BlockAssignment>.Empty))); break;
            default: TestHelpers.AutoHandleNonPriority(eng); TestHelpers.AutoHandleCombat(eng); break;
        }
    }
}
