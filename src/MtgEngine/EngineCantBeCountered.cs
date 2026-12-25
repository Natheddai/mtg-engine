// "Creature spells you control can't be countered" (0.3.72, schema v0.46, DECISIONS D106; ruling ENGINE-2026-12-24-small-shapes, slice B): Rhythm of the Wild.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

/// <summary>The rule static `cantBeCountered` (101.2, 701.6a): `players` you, `spells` the spells it is about, for as long as its source remains.</summary>
internal static class CantBeCountered
{
    internal const string Node = "cantBeCountered", Since = DslVocabulary.Batch14Since;
    internal static readonly string[] Without = { "affected", "while", "zone" };
    internal const string Refused = Node + ": players 'you' and `spells`, a selector of: spell, for as long as its source remains, without affected, while or zone, only";

    internal static RuleStaticDef? Of(JsonElement a)
    {
        string Str(string f) => a.TryGetProperty(f, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()! : "";
        return Str("players") == "you" && Str("duration") == "whileSourceRemains" && !Without.Append("target").Append("whileV06").Any(f => a.TryGetProperty(f, out _))
            && a.TryGetProperty("spells", out var sp) && sp.ValueKind == JsonValueKind.Object && Selectors.Parse(sp).Of == "spell" ? new RuleStaticDef(Node, null, "you", Spells: sp.GetRawText()) : null;
    }
}

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablation (CantBeCounteredTests): the statics aren't read.</summary>
    internal static bool TestCounterable { get; set; }

    /// <summary>Whether a permanent of the spell's controller says that this spell can't be countered. Asked as a counterspell or a ward resolves, just before the one way both end in:
    /// the spell may be targeted and a ward's payment is still asked, but the spell stays where it is and everything else happens (608.2c; Wizards 2019-01-25). A copy of a spell too.</summary>
    private bool SpellCantBeCountered(StackItem spell)
    {
        if (TestCounterable || spell.Kind != StackItemKind.Spell || !Cards.TryGet(spell.DefinitionId, out var def) || def == null) return false;
        foreach (var id in State.Battlefield)
            if (State.Objects.TryGetValue(id, out var o) && EffectHooks.EffectiveRuleStatics(o, State, Cards).Any(rs => rs.Node == CantBeCountered.Node && SpellMatches(rs.Spells!, def, spell.ControllerIndex))
                && Ctl(o, StoredCtl.Conditions) == spell.ControllerIndex) return true;
        return false;
    }
}
