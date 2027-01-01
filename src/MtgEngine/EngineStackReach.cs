using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>PlayerApi 1.38.0 (D124, ruling ENGINE-2026-12-31-screen-facts part 4): the spells and abilities on the stack that, as written, hit all creatures or all permanents of a player: destroy,
/// exile or return them all, damage to each, minus to each, sacrifice of all. Read from the card's effects as they were chosen (modes, overload), never from its name (I9), and whatever the
/// board looks like now.</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (StackReachTests): a narrower group counts as all; every mode counts, chosen or not; whose permanents it says is ignored.</summary>
    [Flags] internal enum ReachAblation { None = 0, NarrowIsAll = 1, EveryMode = 2, Everyones = 4 }
    internal static ReachAblation TestReachAblation { get; set; }

    /// <summary>The seats whose creatures, and whose permanents, this item hits all of; null: nobody's.</summary>
    internal (ImmutableArray<int>? Creatures, ImmutableArray<int>? Permanents) HitsAllOf(StackItem it)
    {
        SortedSet<int>? creatures = null, permanents = null;
        void Group(string selector)
        {
            var sel = EffectHooks.ParseSelectorCached(selector);
            var (c, all) = Whole(sel);
            if (!c && !all) return;
            foreach (var p in State.Players)
            {
                if (!p.IsAlive || sel.Other && p.Index == it.ControllerIndex) continue; // "all other creatures": its controller keeps one
                if ((TestReachAblation & ReachAblation.Everyones) == 0 && sel.Controller switch { null or "any" => false, "you" => p.Index != it.ControllerIndex, "opponent" => p.Index == it.ControllerIndex, _ => true }) continue;
                if (c) (creatures ??= new()).Add(p.Index);
                if (all) (permanents ??= new()).Add(p.Index);
            }
        }
        void Read(AbilityEffect e)
        {
            if (e.List is { } list) foreach (var x in list) Read(x);
            if (e.Results is { } rows) foreach (var r in rows) foreach (var x in r.Effects) Read(x); // 706.2: a row the roll may reach
            if (e.Effect == CardEffect.DestroyAll) Group(AllCreatures);
            else if (e.Word == "group" && e.GroupSelector is { } g && Hits(e)) Group(g);
        }
        if (it.Kind == StackItemKind.Spell)
        {
            if (!Cards.TryGet(it.DefinitionId, out var def) || def == null) return (null, null);
            var views = (TestReachAblation & ReachAblation.EveryMode) != 0 && def.Modal is { } m ? m.Modes.Select(x => x.Spell!) : PartsOf(def, it.Targets, it.Choices).Select(p => p.View);
            foreach (var v in views)
                if (v.SpellEffects is { } effects) foreach (var e in effects) Read(e);
                else if (v.Effect == CardEffect.DestroyAll) Group(AllCreatures);
                else if (v.Effect == CardEffect.DamageAny && v.EffectGroupSelector is { } g) Group(g);
        }
        else
        {
            if (it.Effect == CardEffect.DestroyAll) Group(AllCreatures);
            if (it.Pump is { } one) Read(one);
            foreach (var e in it.Effects ?? ImmutableArray<AbilityEffect>.Empty) Read(e);
        }
        return (creatures?.ToImmutableArray(), permanents?.ToImmutableArray());
    }
    private const string AllCreatures = "{\"mode\":\"each\",\"of\":\"permanent\",\"types\":[\"Creature\"]}";

    /// <summary>Whether what the effect does to its group is a hit. Bonuses, keywords, untapping and the like are not.</summary>
    private static bool Hits(AbilityEffect e) => e.Effect switch
    {
        CardEffect.DestroyGroup or CardEffect.DamageAny or CardEffect.MoveZoneTo or CardEffect.Sacrifice or CardEffect.GainControl => true,
        CardEffect.Pump => e.Power < 0 || e.Toughness < 0 || e.PowerAmount is { Times: < 0 } || e.ToughnessAmount is { Times: < 0 },
        CardEffect.AddCounters => e.CounterKind == "m1m1",
        _ => false,
    };

    private static readonly Selector Plain = EffectHooks.ParseSelectorCached("{\"of\":\"permanent\"}");
    /// <summary>Whether the group is every creature, and every permanent, but for whose they are. Any other word ("attacking", "without flying", "artifact") makes it a narrower one; so does a
    /// field a selector gets later. "Nonland" leaves all creatures (a creature that is also a land aside).</summary>
    private static (bool Creatures, bool Permanents) Whole(Selector s)
    {
        if ((TestReachAblation & ReachAblation.NarrowIsAll) != 0) return (true, false);
        if (!s.AnyOf.IsDefaultOrEmpty) return (s with { AnyOf = Plain.AnyOf }) is var rest && rest.Types.IsEmpty && Whole(rest).Creatures && s.AnyOf.Any(o => Whole(o with { Of = "permanent" }).Creatures) ? (true, false) : (false, false);
        if (s with { Mode = Plain.Mode, Controller = Plain.Controller, Other = false, Types = Plain.Types, AnyTypes = Plain.AnyTypes, NotTypes = Plain.NotTypes } != Plain) return (false, false);
        static bool Creature(string t) => t.Equals("Creature", StringComparison.OrdinalIgnoreCase);
        bool any = s.AnyTypes.IsDefaultOrEmpty, nonland = s.NotTypes.Length == 1 && s.NotTypes[0].Equals("Land", StringComparison.OrdinalIgnoreCase);
        if (!s.NotTypes.IsEmpty && !nonland) return (false, false);
        return ((s.Types.IsEmpty || s.Types.All(Creature)) && (any || s.Types.IsEmpty && s.AnyTypes.Any(Creature)), s.Types.IsEmpty && any && !nonland);
    }
}
