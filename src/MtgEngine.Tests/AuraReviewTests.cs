using System; using System.Collections.Generic; using System.Collections.Immutable; using System.Globalization; using System.Linq; using MtgEngine;
namespace MtgEngine.Tests;
/// <summary>Cases of the Auras review (PR 41): what no test of that slice held.</summary>
public static partial class AuraTests
{
    private const string PYou = "{\"of\":\"player\",\"controller\":\"you\"}";
    private static string PGain(int n) => "{\"node\":\"gainLife\",\"amount\":" + n + ",\"target\":" + PYou + "}";
    private static readonly string[] ProbeCards = {
        C("p_dies", "Enchantment", Aura, Enchant(Creature), "{\"kind\":\"triggered\",\"trigger\":{\"on\":\"dies\",\"source\":" + Host + "},\"effects\":[" + PGain(3) + "]}"),
        C("p_onench", "Enchantment", Aura, Enchant(",\"types\":[\"Enchantment\"]")),
        C("p_onequip", "Enchantment", Aura, Enchant(",\"subtypes\":[\"Equipment\"]"), Bonus(1)),
        C("p_ping", "Enchantment", Aura, Enchant(",\"types\":[\"Artifact\"]"), "{\"kind\":\"static\",\"static\":\"grantAbility\",\"affected\":" + Host + ",\"duration\":\"whileSourceRemains\",\"ability\":{\"kind\":\"activated\",\"costs\":[{\"cost\":\"mana\",\"amount\":\"{0}\"}],\"effects\":[{\"node\":\"addCounters\",\"kind\":\"p1p1\",\"count\":1,\"target\":" + TC + "}]}}"),
        C("p_mirror", "Enchantment", "", "{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterAsCopy\",\"of\":{\"types\":[\"Enchantment\"]},\"optional\":true},\"duration\":\"indefinite\"}"),
        C("p_enchbear", "Enchantment Creature", PT22),
        C("p_gainer", "Creature", PT22, "{\"kind\":\"triggered\"," + SelfEnters + ",\"effects\":[" + PGain(2) + "]}"),
        C("p_theirs", "Enchantment", Aura, Enchant(Creature + ",\"controller\":\"opponent\"")),
    };
    static int Life(GameEngine e, int p = 0) => e.State.Players[p].Life;
    static void ChooseCopy(GameEngine eng, int id) { var q = (EntryChoiceRequest)eng.Pending!; Assert.Equal("copy", q.EntryKind, "copy asked"); LeaveForced.Ok(Say(eng, id.ToString(CultureInfo.InvariantCulture))); }

    /// <summary>603.10a: "when enchanted creature dies" sees the Aura attached, also when both go at once.</summary>
    [MtgTest] public static void Test_AuraP_EnchantedCreatureDies()
    {
        foreach (var how in new[] { "a_kill", "a_wrath", "a_sweep" })
        {
            var eng = New(2, "p_enchbear a_dragon", hand: "p_dies " + how); CastAndSettle(eng, "p_dies", On(eng, "p_enchbear")); int l = Life(eng);
            if (how == "a_kill") CastAndSettle(eng, how, On(eng, "p_enchbear")); else CastAndSettle(eng, how);
            Assert.Equal(l + (how == "a_sweep" ? 5 : 3), Life(eng), how); // a_sweep: 2 more, for the two it destroyed
            Assert.True(In(eng, Zone.Graveyard, "p_dies"), how + ": the Aura follows"); Done(eng);
        }
    }
    /// <summary>704.5m: an Aura on an Aura falls one check later.</summary>
    [MtgTest] public static void Test_AuraP_Chain()
    {
        var eng = New(2, "a_bear", hand: "a_plain p_onench a_kill"); CastAndSettle(eng, "a_plain", On(eng, "a_bear")); CastAndSettle(eng, "p_onench", On(eng, "a_plain"));
        Assert.Equal<int?>(On(eng, "a_plain"), HostId(eng, "p_onench"), "on the Aura"); int from = eng.Log.Count;
        CastAndSettle(eng, "a_kill", On(eng, "a_bear")); Assert.True(In(eng, Zone.Graveyard, "a_plain") && In(eng, Zone.Graveyard, "p_onench"), "both gone");
        Assert.Equal(2, Checks(eng, "704.5m", from), "one check each"); Done(eng);
    }
    /// <summary>An Aura on an Equipment stays when the Equipment moves and when the equipped creature dies.</summary>
    [MtgTest] public static void Test_AuraP_OnEquipment()
    {
        var eng = New(2, "a_bear a_dragon a_blade", hand: "p_onequip a_kill"); int bl = On(eng, "a_blade"); CastAndSettle(eng, "p_onequip", bl);
        foreach (var c in new[] { "a_bear", "a_dragon" }) { LeaveForced.Ok(ActivatedAbilityTests.Act(eng, 0, bl, 0, On(eng, c))); Settle(eng); Assert.Equal<int?>(On(eng, c), HostId(eng, "a_blade"), "equipped"); Assert.Equal<int?>(bl, HostId(eng, "p_onequip"), "still on the blade"); Assert.Equal((2, 2), PT(eng, On(eng, c)), "the bonus isn't the creature's"); }
        CastAndSettle(eng, "a_kill", On(eng, "a_dragon")); Assert.True(HostId(eng, "a_blade") == null && HostId(eng, "p_onequip") == bl, "unequipped, still enchanted"); Done(eng);
    }
    /// <summary>A granted targeted ability asks for its own target, not the Aura's.</summary>
    [MtgTest] public static void Test_AuraP_GrantedAbilityTarget()
    {
        var eng = New(2, "a_art", "a_bear", hand: "p_ping"); CastAndSettle(eng, "p_ping", On(eng, "a_art")); int bear = On(eng, "a_bear");
        LeaveForced.Ok(ActivatedAbilityTests.Act(eng, 0, On(eng, "a_art"), 0, bear)); Settle(eng); Assert.Equal((3, 3), PT(eng, bear), "a counter on the creature"); Done(eng);
    }
    /// <summary>303.4f-g, 707.2: an enchantment that enters as a copy of an Aura asks what it enchants; cast with nothing legal it goes to the graveyard, returned from exile it stays there.</summary>
    [MtgTest] public static void Test_AuraP_CopyOfAnAura()
    {
        var eng = New(2, "a_bear a_dragon", hand: "a_plain p_mirror"); CastAndSettle(eng, "a_plain", On(eng, "a_bear")); int first = On(eng, "a_plain");
        CastAndSettle(eng, "p_mirror"); ChooseCopy(eng, first); Settle(eng);
        Assert.True(Options(Asked(eng, 0)).SetEquals(new[] { On(eng, "a_bear"), On(eng, "a_dragon") }), "hosts"); Choose(eng, On(eng, "a_dragon")); Settle(eng);
        Assert.Equal((3, 3), PT(eng, On(eng, "a_dragon")), "the copy's bonus"); Done(eng);
        // "Enchant creature an opponent controls" copied by that opponent's opponent with none there.
        eng = New(2, "a_bear", hand: "p_mirror", theirHand: "p_theirs"); eng.TestMoveObject(Card(eng, 1, "p_theirs"), Zone.Battlefield); Choose(eng, On(eng, "a_bear")); Settle(eng);
        CastAndSettle(eng, "p_mirror"); ChooseCopy(eng, On(eng, "p_theirs")); Settle(eng);
        Assert.True(In(eng, Zone.Graveyard, "p_mirror") && eng.State.Stack.IsEmpty && eng.Pending is PriorityActionRequest, "303.4g: the graveyard"); Done(eng);
    }
    /// <summary>303.4a: the caster is "you": an "enchant creature an opponent controls" Aura has only their creatures; and it falls off when you take the creature.</summary>
    [MtgTest] public static void Test_AuraP_OpponentsCreature()
    {
        var eng = New(2, "a_dragon a_steal", "a_bear", hand: "p_theirs"); int id = TestHelpers.HandCardOf(eng, 0, "p_theirs"); Cast(eng, "p_theirs", On(eng, "a_bear")); Settle(eng); Assert.Equal<int?>(On(eng, "a_bear"), HostId(eng, "p_theirs"), "theirs");
        LeaveForced.Ok(ActivatedAbilityTests.Act(eng, 0, On(eng, "a_steal"), 0, On(eng, "a_bear"))); Settle(eng); Assert.True(In(eng, Zone.Graveyard, "p_theirs"), "you control it now: 704.5m"); Done(eng);
    }
    /// <summary>InTurnOrder beyond Auras: creatures of three owners come back in turn order from the active player, in one event, each owner's trigger once.</summary>
    [MtgTest] public static void Test_AuraP_CreaturesReturnInTurnOrder()
    {
        var eng = New(3, "", "p_gainer", "p_gainer", hand: "a_light a_light a_light a_sweep", theirHand: "");
        var g = new[] { 2, 1 }.Select(p => On(eng, "p_gainer", p)).ToArray(); Light(eng, g[0]); Light(eng, g[1]); int from = eng.Log.Count; int a = Life(eng, 1), b = Life(eng, 2);
        CastAndSettle(eng, "a_sweep"); Settle(eng);
        var back = eng.Log.Skip(from).OfType<ObjectMovedZoneEvent>().Where(m => m.NewObject is { Zone: Zone.Battlefield, DefinitionId: "p_gainer" }).Select(m => m.NewObject.OwnerIndex).ToArray();
        Assert.True(back.SequenceEqual(new[] { 1, 2 }), "turn order: " + string.Join(",", back)); Assert.Equal((a + 2, b + 2), (Life(eng, 1), Life(eng, 2)), "each trigger once"); Done(eng);
    }
    /// <summary>The Aura's own controller leaves: the Aura is gone, the creature is as before; the creature's controller leaves: the Aura goes to your graveyard.</summary>
    [MtgTest] public static void Test_AuraP_PlayersLeave()
    {
        foreach (int who in new[] { 0, 1 })
        {
            var eng = New(3, "", "a_bear", hand: "a_plain"); CastAndSettle(eng, "a_plain", On(eng, "a_bear")); eng.LeavePlayer(who); Settle(eng);
            if (who == 0) Assert.True(!eng.State.Objects.Values.Any(o => o.DefinitionId == "a_plain") && PT(eng, On(eng, "a_bear")) == (2, 2), "gone with you"); else Assert.True(In(eng, Zone.Graveyard, "a_plain"), "704.5m"); Done(eng);
        }
    }
    /// <summary>Bounce and replay: an Aura returned to hand is unattached there and can be cast again on another creature.</summary>
    [MtgTest] public static void Test_AuraP_FlickeredHost()
    {
        var eng = New(2, "a_bear a_bounce", hand: "a_plain a_kill"); CastAndSettle(eng, "a_plain", On(eng, "a_bear")); CastAndSettle(eng, "a_kill", On(eng, "a_bear"));
        Assert.True(In(eng, Zone.Hand, "a_bear") && In(eng, Zone.Hand, "a_plain"), "both to hand"); CastAndSettle(eng, "a_bear"); CastAndSettle(eng, "a_plain", On(eng, "a_bear")); Assert.Equal((3, 3), PT(eng, On(eng, "a_bear")), "again"); Done(eng);
    }
    /// <summary>702.16b-c: the printed Ethereal Armor and Ossification take their colour from their mana cost: a creature with protection from white is no target.</summary>
    [MtgTest] public static void Test_AuraP_ColourFromTheManaCost()
    {
        foreach (var id in new[] { "ethereal_armor", "all_that_glitters", "ossification" }) Assert.True(Db().Get(id).Colors?.SequenceEqual(new[] { "W" }) == true, id + " is white");
        var eng = New(2, "a_bear a_pro plains plains", hand: "ethereal_armor"); Assert.False(Auras.LegalHost(-1, eng.Cards.Get("ethereal_armor"), eng.Cards.Get("ethereal_armor").Colors, 0, O(eng, On(eng, "a_pro")), eng.State, eng.Cards), "protection from white");
    }
}
