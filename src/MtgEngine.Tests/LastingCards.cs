using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MtgEngine;
using static MtgEngine.Tests.CombatCards;
using static MtgEngine.Tests.WardTests;

namespace MtgEngine.Tests;

/// <summary>What ChangelingTests, RiotTests, CantBeCounteredTests and LastingGrantsTests share (D106): the three cards from data/shapes/types-*.json, the cards they meet, and made-up "y_" cards.</summary>
internal static class LastingCards
{
    internal const string Mauler = "taurean_mauler", Rhythm = "rhythm_of_the_wild", Sensei = "sensei_golden_tail";
    internal const string MaulerFile = "types-taurean-mauler", RhythmFile = "types-rhythm-of-the-wild", SenseiFile = "types-sensei-golden-tail";
    private static string Lord(string filter) => ",\"abilities\":[{\"kind\":\"static\",\"static\":\"modifyPT\",\"power\":1,\"toughness\":1,\"duration\":\"whileSourceRemains\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"controller\":\"you\",\"types\":[\"Creature\"]," + filter + "}}]";
    internal static string Uncounter(string spells, string more = "") => "{\"kind\":\"static\",\"static\":\"cantBeCountered\",\"players\":\"you\",\"spells\":{\"of\":\"spell\"" + spells + "},\"duration\":\"whileSourceRemains\"" + more + "}";
    private static readonly string[] Extra =
    {
        C("y_dwarves", "Enchantment", "{1}", Lord("\"subtypes\":[\"Dwarf\"]")), C("y_cast", "Enchantment", "{1}", ",\"abilities\":[" + Gain("castSpell", "{\"of\":\"spell\",\"controller\":\"you\",\"subtypes\":[\"Dwarf\"]}", 1) + "]"),
        C("y_dies", "Enchantment", "{1}", ",\"abilities\":[" + Gain("dies", "{\"of\":\"permanent\",\"controller\":\"you\",\"subtypes\":[\"Dwarf\"]}", 1) + "]"),
        C("y_seek", "Sorcery", "", ",\"manaCost\":\"{0}\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"search\",\"filter\":{\"of\":\"card\",\"anySubtypes\":[\"Dwarf\",\"Dragon\"]},\"reveal\":true,\"destination\":\"hand\",\"shuffle\":\"after\"}]}"),
        C("y_blank", "Enchantment", "{1}", ",\"abilities\":[{\"kind\":\"static\",\"static\":\"removeAllAbilities\",\"duration\":\"whileSourceRemains\",\"affected\":{\"of\":\"permanent\",\"mode\":\"each\",\"types\":[\"Creature\"]}}]"),
        C("y_everyone", "Creature", "{1}", ",\"supertypes\":[\"Legendary\"]" + Body("Shapeshifter", 1, 1, ",\"keywords\":[\"changeling\"]")), C("y_typeless", "Artifact Creature", "{1}", ",\"power\":1,\"toughness\":1"),
        C("y_rioter", "Creature", "{1}", Body("Lizard", 2, 2, ",\"keywords\":[\"riot\"]")), C("y_free", "Creature", "", ",\"manaCost\":\"{0}\"" + Body("Bear", 2, 2)),
        C("y_tapped", "Enchantment", "{1}", ",\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"other\",\"affected\":{\"of\":\"permanent\",\"types\":[\"Creature\"]}},\"instead\":{\"node\":\"enterTapped\"},\"duration\":\"indefinite\"}]"),
        C("y_token", "Sorcery", "", ",\"manaCost\":\"{0}\",\"spell\":{\"targets\":\"none\",\"effects\":[{\"node\":\"createToken\",\"name\":\"Ape\",\"types\":[\"Creature\"],\"subtypes\":[\"Ape\"],\"power\":3,\"toughness\":3,\"count\":1,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}"),
        C("y_clone", "Creature", "", ",\"manaCost\":\"{0}\"" + Body("Shapeshifter", 0, 0, ",\"abilities\":[{\"kind\":\"replacement\",\"replaces\":{\"event\":\"entersBattlefield\",\"scope\":\"self\"},\"instead\":{\"node\":\"enterAsCopy\",\"of\":{\"of\":\"permanent\",\"types\":[\"Creature\"]},\"optional\":true},\"duration\":\"indefinite\"}]")),
        C("y_sure", "Enchantment", "{1}", ",\"abilities\":[" + Uncounter("") + "]"), C("y_warded", "Creature", "{1}", Body("Wall", 0, 5, ",\"abilities\":[{\"kind\":\"static\",\"static\":\"grantKeyword\",\"keyword\":\"ward\",\"cost\":\"{2}\",\"duration\":\"whileSourceRemains\",\"affected\":{\"self\":true}}]")),
        C("y_zap", "Instant", "", ",\"manaCost\":\"{0}\",\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"damage\",\"amount\":2,\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}"),
    };
    private static CardDatabase? _db;
    internal static CardDatabase Db()
    {
        if (_db != null) return _db;
        var all = CombatCards.Db().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in new[] { MaulerFile, RhythmFile, SenseiFile, "banner-kondas-banner", "b7b-vanquishers-banner", "b6a3-haven", "b5-takeno" }.Select(AuraTests.Shape).Append("{\"schemaVersion\":\"0.46\",\"cards\":[" + string.Join(",", Extra) + "]}").SelectMany(j => DslLoader.LoadFromJson(j).All))
        { Assert.True(d.Supported, $"setup: {d.Id} ({d.UnsupportedReason})"); all[d.Id] = d; }
        return _db = new CardDatabase(all.Values);
    }
    /// <summary>As CombatCards.Game, with these cards. What is there from the start entered with the first answer to every question (riot: the counter).</summary>
    internal static GameEngine Play(ulong seed, int players, (int P, string Id)[] perms, params string[] spells)
    {
        var eng = BoardOn(Db(), seed, Enumerable.Range(0, players).Select(p => p == 0 ? 6 : 0).ToArray(), perms, spells); Rested(eng); return eng;
    }
    internal static (int, int) PT(GameEngine eng, int id) => EffectHooks.LayeredPT(O(eng, id), eng.State, eng.Cards);
    internal static List<string> Subs(GameEngine eng, int id) => EffectHooks.DerivedTypes(O(eng, id), eng.State, eng.Cards).subtypes;
    internal static int CastFree(GameEngine eng, int p, string id, int? target = null) { int h = Put(eng, p, id, Zone.Hand); PassTo(eng, p); TestHelpers.Cast(eng, p, h, target); if (eng.Pending is ManaSourcesRequest m) Ok(eng.SubmitDecision(new ManaSourcesResponse(m.RequestId, p, m.Suggested))); if (eng.Pending is ManaPaymentRequest y) Ok(eng.SubmitDecision(new ManaPaymentResponse(y.RequestId, p, null))); if (eng.State.Stack.All(i => i.DefinitionId != id)) throw new Exception($"setup: {id} isn't cast: {eng.Pending}"); return eng.State.Stack.Last(i => i.DefinitionId == id).StackId; }
    /// <summary>Runs until an entry choice or an order of replacements is asked, or the stack is empty; nothing of that is answered.</summary>
    internal static DecisionRequest? Entering(GameEngine eng)
    {
        bool was = TestHelpers.AutoAnswerEntryChoice, ord = TestHelpers.AutoAnswerReplacementOrder; TestHelpers.AutoAnswerEntryChoice = TestHelpers.AutoAnswerReplacementOrder = false;
        try { LeaveForced.Until(eng, e => e.Pending is EntryChoiceRequest or ReplacementOrderRequest || e.State.Stack.IsEmpty); } finally { TestHelpers.AutoAnswerEntryChoice = was; TestHelpers.AutoAnswerReplacementOrder = ord; }
        return eng.Pending is EntryChoiceRequest or ReplacementOrderRequest ? eng.Pending : null;
    }
    internal static void Say(GameEngine eng, string answer) { var q = (EntryChoiceRequest)eng.Pending!; Ok(eng.SubmitDecision(new EntryChoiceResponse(q.RequestId, q.PlayerIndex, answer))); }
    internal static void Order(GameEngine eng, bool reversed = false)
    {
        var q = (ReplacementOrderRequest)eng.Pending!; Ok(eng.SubmitDecision(new ReplacementOrderResponse(q.RequestId, q.PlayerIndex, reversed ? q.CandidateReplacementIds.Reverse().ToImmutableArray() : q.CandidateReplacementIds)));
    }
}
