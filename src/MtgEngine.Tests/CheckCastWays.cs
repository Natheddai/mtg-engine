using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;

namespace MtgEngine.Tests;

/// <summary>check-card's stage for D101: a spell with overload or flashback is cast once that way (its ordinary cast is the smoke scenario), and a card that lets you pay by mana value has a
/// spell it covers cast so.</summary>
internal static class CheckCastWays
{
    private static readonly string Helpers = "{\"schemaVersion\":\"0.44\",\"cards\":[" + string.Join(",", "WUBRG".Select(c => "{\"id\":\"cw_" + c + "\",\"oracleId\":\"cw_" + c + "\",\"name\":\"cw_" + c + "\",\"manaCost\":\"{" + c + "}\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":4}"))
        + ",{\"id\":\"cw_sam\",\"oracleId\":\"cw_sam\",\"name\":\"cw_sam\",\"manaCost\":\"{1}{W}{W}\",\"types\":[\"Creature\"],\"subtypes\":[\"Samurai\"],\"power\":1,\"toughness\":1}]}";

    internal static string Run(CardDatabase db, CardDefinition def)
    {
        bool permits = def.RuleStatics?.Any(r => r.Node == DslVocabulary.CastForManaValue) == true;
        string way = def.OverloadCost != null ? Ways.Overload : def.Flashback != null ? Ways.Flashback : permits ? Ways.ManaValue : "";
        if (way == "" || def.FrontFaceOf != null) return "";
        var with = new CardDatabase(db.All.Concat(DslLoader.LoadFromJson(Helpers).All).Prepend(CheckModes.FuzzPlateau).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()));
        var (said, beside) = DescribedBoard.Beside(new CardDatabase(DslLoader.LoadFromJson(CheckModes.Helpers).All.Concat(with.All)), def); with = said; // D127: what its target describes
        var both = "WUBRG".SelectMany(c => new[] { (0, "cw_" + c), (1, "cw_" + c) });
        var eng = WardTests.BoardOn(with, 9950, new[] { 1, 1 }, both.Concat(new[] { (1, "cm_rock"), (1, "cm_shrine") }).Concat(beside).ToArray(), new[] { def.Id, "cw_sam" });
        int card = WardTests.Put(eng, 0, permits ? "cw_sam" : def.Id, way == Ways.Flashback ? Zone.Graveyard : Zone.Hand);
        if (permits) WardTests.Put(eng, 0, def.Id, Zone.Battlefield);
        WardTests.PassTo(eng, 0);
        foreach (var c in new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green, ManaColor.Colorless }) eng.TestFact(new ManaAddedEvent(0, 0, c, 6));
        CastWaysTests.Pay = way;
        int on = -1;
        if (def.Effect == CardEffect.CounterTargetSpell)
        { // 0.3.91 (Fervent Denial): a spell of player 1's to counter
            int theirs = WardTests.Put(eng, 1, "cw_sam", Zone.Hand); ActivatedAbilityTests.NextMain(eng, 1); eng.TestFact(new ManaAddedEvent(0, 1, ManaColor.White, 3)); WardTests.PassTo(eng, 1);
            TestHelpers.Cast(eng, 1, theirs); foreach (var c in new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green, ManaColor.Colorless }) eng.TestFact(new ManaAddedEvent(0, 0, c, 6));
            WardTests.PassTo(eng, 0); on = eng.State.Stack.Last().StackId;
        }
        try { if (on >= 0) ModesTests.Say(eng, ModesTests.Start(eng, 0, card, -1), null, null, on); else ModesTests.Say(eng, ModesTests.Start(eng, 0, card, -1), null, null); } finally { CastWaysTests.Pay = null; }
        var cast = eng.Log.OfType<SpellCastEvent>().LastOrDefault();
        if (cast?.DefinitionId != (permits ? "cw_sam" : def.Id)) throw new Exception($"{way}: not cast");
        if (!permits && cast.Choices?.Way != way) throw new Exception($"{way}: cast another way");
        TestHelpers.ResolveAll(eng);
        if (way == Ways.Flashback && !eng.State.Exile.Any(x => eng.State.Objects[x].DefinitionId == def.Id)) throw new Exception("flashback: not exiled after it resolved");
        CostModifierTests.Finish(eng);
        return $"; cast once with {(way == Ways.ManaValue ? "generic mana for a spell it covers" : way)}";
    }
}
