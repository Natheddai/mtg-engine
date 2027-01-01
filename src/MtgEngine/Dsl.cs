using System.Collections.Immutable;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
// Card DSL v0.1: versions, capabilities manifest, and the DSL-driven card loader.
// Contract: schema/card-dsl.v0.1.json + schema/card-dsl-v0.1-spec.md.
// Loader rule: structural/version problems throw (fail the file); unknown or
// unimplemented NODES mark that card unsupported with a reason (never a crash,
// never a silent no-op). Unsupported cards reject at cast time with the reason.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MtgEngine;

/// <summary>Engine version, reported by the capabilities manifest and check-card.</summary>
public static class EngineVersion
{
    public const string Current = "0.3.91"; // 0.3.91: one effect on any permanent a card can describe (v0.50, D127). 0.3.90: repeat something N times (733.2, D126); an activated ability may target by power, toughness or mana value; no new shapes. 0.3.89: what each permanent makes for mana, floating mana, what more a player could make, what on the stack hits everything (D124), no new shapes. 0.3.88: identical tokens as one group (D122), no new shapes. 0.3.87: what a player reads: trigger lines, why there is no legal target, public choices (D121), no new shapes. 0.3.86: life, damage, counters, power and toughness, mana and computed amounts are held at one billion instead of turning over (D120), no new shapes. 0.3.85: mana sources with a spending restriction are counted by the offer check and planned, for what the restriction allows (106.6), no new shapes. 0.3.84: a search with nothing to find still asks its searcher, no new shapes. 0.3.83: what a board with many mana sources can pay, no new shapes. 0.3.82: creature cards with a prepare spell: prepared, its copy cast from exile, "if there are N or more [types] cards in your graveyard", a token copy of a card exiled from a graveyard (D119). 0.3.81: Sagas: lore counters, chapters and the sacrifice after the last one, an attack tax until your next turn (D118). 0.3.80: "attacks each combat if able", every player rolls and the highest opponents can't be attacked (D117). 0.3.79: copies of anything on the stack, new targets, a number added to a roll (D116). 0.3.78: big boards at a normal pace (D115), no new shapes. 0.3.77: what a player who left controlled is exiled (D111), the monarch (D112), finality counters and creatures cast from the graveyard (D113), sneak (D114). 0.3.76: the top card of a library seen and cast from, hideaway and the card played from under it (D110). 0.3.75: Class levels, extra dice with the lowest ignored, a permanent put beneath the top X cards of a library, "exile this" as a cost (D109). 0.3.74: the first planeswalker cards: "up to one target" in abilities, a tapped creature as a target, exile until its owner's next end step, one creature kept for each player, a permanent chosen by each player, an attack limit, loyalty abilities at instant speed (D108). 0.3.73: planeswalkers, the rule (D107). 0.3.72: changeling, riot, "creature spells you control can't be countered", indefinite bushido and creature types (D106). 0.3.71: goad and attack requirements, "attacks and isn't blocked", "assigns no combat damage this turn", "when you do" after a token (D105). 0.3.70: token copies made by an ability, beginning of combat, no legend rule for some permanents (D104). 0.3.69: paying {X} as an ability resolves; Equipment for some creatures; counters counted on entry (D103). 0.3.68: ordering questions name their items; mana in any combination of colours (D102). 0.3.67: ways to pay: overload, flashback, by mana value (D101). 0.3.66: casting while resolving (D100). 0.3.65: play from exile (D99). 0.3.64: Auras (D98). 0.3.63: convoke, improvise, mana riders with effects (D97). 0.3.62: {X} costs (D96). 0.3.61: modes, gift a card (D95). 0.3.60: ward as a triggered ability (D94). 0.3.59: E10 (mana, dice and counted amounts; D93). 0.3.58: E9b (triggers and mass effects). 0.3.57: E9a (equip and casting costs). 0.3.56: E8b (look at the top cards, pay as it resolves, "when you do", whenever you gain life, a colour or creature type chosen on resolution, cards put back on top; v0.39, D90). 0.3.55: E8a (storied and the enduring story, static gates and groups of tokens and attached permanents, castAsThoughFlash, extraTrigger, additional lands, sacrifice N; v0.38, D89). 0.3.54: E7b (chosen type in statics and cast triggers, named counters, counted static bonuses, a group losing keywords, "cast or copy"; v0.37, D88). 0.3.53: E7a (chosen targets in triggered effects and lists, attach with the trigger object, activated tokens and groups, its controller searches; v0.36, D87). 0.3.52: E6c (checker gaps: manifest effectsImplemented, check-card smoke; no schema change). 0.3.51: E6b (spell continuous effects on a group or any target word, effect lists of 3, the effect condition `if` (is, compare), dice results tables, the amount kind diceResult; v0.35; D86). 0.3.50: E6a part 4 (scry: ScryRequest, LibraryScriedEvent, effect node scry in effect lists and as a triggered effect; v0.34; review F1-F3 of part 3: linked returns of one event together, a blink's exile of several targets one event, citations). 0.3.49: E6a part 3 (zone returns: graveyard card targets, return to the battlefield, blinks, any-number spell targets, delayed returns, linked exile; D84). 0.3.48: E6a part 2 (a spell's discard cost, the discard effect, chosen permanents, tokens in spell lists; D83). 0.3.47: E6a part 1 (destroy any permanent type: chosen-target destroy by word targetPermanent/targetArtifact/targetEnchantment in triggered and activated abilities and spells; v0.31). 0.3.46: // 0.3.46: E5b part 2 (effect lists of 2 in spells and triggered abilities, ifYouDidNot, Swords to Plowshares, The Reaver Cleaver, Scourge of Valkas, Warstorm Surge and Dragon Tempest trigger-object reads). 0.3.45: E5b, card batch 5 part 1 (static computed amounts in layer 7c: count and keywordValue; filtered static affected groups; schema v0.29; ruling batch5, walkthrough go-ahead PR 20). 0.3.44: E5a, 616.1f for draws, life changes and moves not to the battlefield (order re-checked and re-asked each step, D79; INT-46; the 0.3.41 damage test switch removed; schema unchanged; ruling batch5a, walkthrough go-ahead 5b4af47). 0.3.43: W1, build warnings cleaned up (no behaviour change). 0.3.42: card batch 4 (damage in two stages with the 616.1 order re-checked and re-asked, Torbran, Opal-Eye, Worship, Dragonborn; attack costs and Phyrexian mana; block requirements; can't cast; extra combat; graveyard casting this turn; channel; end-of-combat land; two-mana Treasures; no maximum hand size; myriad; reflexive triggers; schema v0.28; rulings batch4 and walkthrough review 3e69875). 0.3.41: the combat preview (PreviewCombat, PreviewBlocks: a sandbox engine plays the combat through the engine's own code with stated defaults, the real game untouched, I24, D67), menace and every "N or more" block minimum checked (802.4b, D7 retired), IsManaAbility, TargetsRequired, EntersTapped, a search is a library move (O-39), the checker's ifControls fix (F4); schema unchanged; rulings combat-preview and credit-rules, review bb8ae06. 0.3.40: a Treasure pays while casting (mana abilities that tap and/or sacrifice their source are planned and picked, sacrificed last), a cast or activation nothing can pay for is refused at its start and a costlier target at its choice, every cast and activation step can be cancelled back to priority (D75; schema unchanged; rulings d4d8d32-treasure-cancel, review 0848ff3). 0.3.39: card text says what each card does (every ability part, granted abilities, tokens), menu and search sentences, search requests name the library's cards to their own seat, deterministic builds and a release check (D74; schema unchanged; rulings 72e517c-card-text, review 191d33b). 0.3.38: card batch 3, lands and entering (entry choices and reveal, other-scope entries, enter as a copy, chosen type/colour, token entries (O-16 closed), tagged and hybrid mana, mana combinations, couldProduce, activateIf conditions, faces and transform, damage to each, random choice); double strike with first strike (510.4); checker fixes; schema v0.27; rulings 72e517c-batch3, 41a321a, 41a321a-double-strike. 0.3.37: card batch 2, triggers, counters and conditions (castSpell, becomesTapped, becomesTarget + by, attacks alone, entered untapped, hone counters, triggered addCounters, chosen targets of any controller with ward at placement, triggerPlayer, eventAmount, damage source, attachedBy, anyOf, v0.6 intervening-if; schema v0.26; ruling 6233943). 0.3.36: card batch 1, Equipment and keyword grants (protection, shroud, landwalk, granted ward, can't be blocked, static while-conditions, graveyard statics, equip qualities, granted abilities, trigger subjects; schema v0.25; ruling 3e2c7b6). 0.3.35: an Equipment trigger attaches it to a chosen creature (triggerTarget.implementsAlso, supertypes in triggerTarget.fields; 301.5b) and spells give target creature a keyword or +N/+M until end of turn (spellTriples; 611.2c); schema unchanged; ruling deb93ed-card-pool. 0.3.34: mana abilities while paying (601.2g, 605.3a; ManaSourcesRequest, PlayerApi 1.1.0; targets by affordability, D68; schema unchanged; ruling 84d2701). 0.3.33: cards with more than one card type (CardKind removed, manifest v06.cardTypeSets, 302.6 for a land that is a creature; schema unchanged; ruling 5d9d7e3). 0.3.32: the player surface 1.0.0 (PlayerApi, views, seat handle, Payable/Affordable/ManaPlan, internal back doors; schema unchanged; rulings f6a4b8c, f6653ff). 0.3.31: prevention by origin (615.7 shield vs 615.10 each event), amount "all", replacement gate `turn` (Frodo; schema v0.24; ruling 767b7d2). 0.3.30: dice (706: rollDice, rollsDice, a triggered "damage to itself"; schema v0.23; ruling 348cdd9). 0.3.29: "you may" (optional effects, 603.5/608.2d; schema v0.22; ruling 55a36c4). 0.3.28: triggered targets + attach (603.3d; schema v0.21; ruling 55a36c4). 0.3.27: 0.3.27: tokens from triggers (createToken, token abilities, sacrifice; schema v0.20; ruling 708cf4d). 0.3.26: 0.3.26: commander trigger events (blocks, becomesBlocked, isDealtDamage, orOn, triggered pump, bushido; schema v0.19; ruling 684f7ce). 0.3.25: computed amounts (schema v0.18, 608.2h/107.1b, D57; ruling 9571415). 0.3.24: command zone part B (903.9b incl. draws, INT-17/INT-18, D56; ruling 04ed6c9). 0.3.23: command zone part A (903.6-903.8, 704.6c/d, 903.10a; INT-16; ruling 4a1c595). 0.3.22: cost modifiers part 2 + printed colours (schema v0.17; ruling 11dcff7). 0.3.21: cost modifiers part 1 (601.2f; schema v0.16; INT-14; ruling d4391ad). 0.3.20: slice J part 4 (copy-target choice after a leave, F1; keep the old targets, F4; ruling 2d60a72). 0.3.19: slice J part 3 (players leaving at any time: Part B; checker ability-cost mana; ruling 8e30398). 0.3.18: slice J part 2 (simultaneous entry, J guard lifted; checker smoke mana; ruling a47c668). 0.3.17: slice J guard (search: one card onto the battlefield at most; ruling d311b70). 0.3.16: slice I (library search, CR 701.23/701.24; ruling 8217061). 0.3.15: slice H (intrinsic land mana, CR 305.6/305.7; ruling 2b38e8b). 0.3.14: slice G (G0 paused-counter fix; Bofur/Gloin effects; checker helper mana; ruling eb03fc5). 0.3.13: slice F (Adventure, CR 716; ruling 8fc04fd). 0.3.12: slice E1 (tokens cease to exist, 704.5d; ruling f5a33fc). 0.3.11: slice D (check-card entry check on lands, published checker; addManaIdentity, INT-7; predefined Treasure, createToken colors; ruling 19f32e5) + 0.3.10: slice C0 (counters do not survive a zone change; step/draw trigger scope) + C1 (entersBattlefield self replacements, unless, INT-6; ruling 5a5c02b) + 0.3.9: stored-controller sweep + I23 (ruling 7a205ad) + 0.3.8: E2 attacks/combat damage, INT-5 (ruling b40c0c9) + 0.3.7: E1 watcher triggers (ruling 4ff86d6) + 0.3.6: T1 plain Enchantment type + enchantment subtype gate (ruling 669541a) + 0.3.5: slice AE (Artifact type, Equipment, equip, 704.5n, 613.7e) + 0.3.4: D1 copy commit (707.2: a copy has the copied abilities) + 0.3.3: schema v0.8 (ability anyOf; ruling 9be8fc7 F1) and contract fixes + 0.3.2: slice B2 effect lists, mana abilities, resolution-created effects (DSL 0.7) + 0.3.1: slice B1 generic activated abilities + CR 2026-11-06 + Phase 2 engine + Part-A hardening + one-shot wiring + v0.2 vocabulary + durations/expiry + layers/derived reads + replacement hook + copy slices + compat retirement + pump→modifyPT loader migration + 616.1 interactive replacement ordering + instead draw/gainLife substitution + spell-position shields + copy choose/tokens + gain doubling + combat-only damage scope + cross-kind instead (draw→token, damage→draw/life/token) + I19 token-sink invariant + table-driven contract keys (layouts, dslAccepted, insteadPairings, copyNewTargets, insteadTargets) + manifest limits (cardTypes, supertypes, spellTriples, effectsPerAbility, activatedShapes, ward, unsupportedCardKeys, selfScopedTriggerEvents; effectTargets derived)
}

/// <summary>DSL version support: accept MAJOR equal, MINOR less-or-equal (spec §1).</summary>
public static class DslVersion
{
    public const int SupportedMajor = 0;
    public const int SupportedMinor = 50; // 0.3.91: v0.50 = v0.49 as 0.3.80 to 0.3.90 shipped it (frozen) + D127 (Batch18Since). 0.3.80: v0.49 = v0.48 as 0.3.79 shipped it (frozen) + D117, from 0.3.81 D118 and from 0.3.82 D119 (Batch17Since). 0.3.79: v0.48 = v0.47 as 0.3.77 and 0.3.78 shipped it (frozen) + D116 (Batch16Since). 0.3.77: v0.47 = v0.46 as 0.3.76 shipped it (frozen) + D112 to D114 (Batch15Since). 0.3.71: v0.46 = v0.45 as 0.3.70 shipped it + D105 + D106 (0.3.72) (Batch14Since). 0.3.69: v0.45 = v0.44 as 0.3.67 shipped it (frozen) + D102 (first shipped in 0.3.68 under v0.44) + D103 and D104 (Batch13Since). 0.3.66: v0.44 = v0.43 + casting while resolving (Batch12Since, D100). 0.3.61: v0.43 = v0.42 + modes and gift (Batch11Since) + {X} costs (0.3.62, D96) + convoke and riders with effects (0.3.63, D97) + Auras, `anyTypes` in counts (0.3.64, D98) + exileTop, delayed, ifChosen (0.3.65, D99). 0.3.59: v0.42 = v0.41 + E10 (Batch10Since). 0.3.58: v0.41 = v0.40 + E9b (Batch9bSince). 0.3.57: v0.40 = v0.39 + E9a (Batch9aSince). 0.3.56: v0.39 = v0.38 + E8b (Batch8bSince). 0.3.55: v0.38 = v0.37 + E8a (Batch8aSince). 0.3.54: v0.37 = v0.36 + E7b (Batch7bSince). 0.3.53: v0.36 = v0.35 + E7a (Batch7aSince). 0.3.51: v0.35 = v0.34 + card batch 6b (Batch6bSince: spell pump/grantKeyword/untap on a group, new spell target words, lists of 3, effect `if`, rollDice results, diceResult). 0.3.50: v0.34 = v0.33 + card batch 6a part 4 (Batch6a4Since: effect node scry, 701.22). 0.3.49: v0.33 = v0.32 + card batch 6a part 3 (Batch6a3Since: zone returns, blinks, linked exile). 0.3.48: v0.32 = v0.31 + card batch 6a part 2 (Batch6a2Since: spell additionalCosts discard, effect node discard, createToken tapped, effect-list shapes destroy.targetPermanent / createToken.you / createToken.targetController / discard.you, triggered moveZone of a chosen permanent). 0.3.47: v0.31 = v0.30 + card batch 6a part 1 (Batch6aSince: destroy of any permanent type by target word). 0.3.46: 0.3.46: v0.30 = v0.29 + card batch 5 part 2 (Batch5bSince: effect lists of 2 in spells and triggered abilities, ifYouDidNot, ref targetController, statOf of triggerObject, recipient anyOf player or planeswalker, keywords at triggerSource on entersBattlefield, grantKeyword on the trigger object); 0.3.45: v0.29 = v0.28 + card batch 5 (Batch5Since: amounts in statics, filtered affected, effect lists in spells and triggers, ifYouDidNot, targetController, statOf triggerObject, recipient anyOf); 0.3.42: v0.28 = v0.27 + card batch 4 (see Batch4Since and the manifest's *Since tables); 0.3.38 → 0.3.38: v0.27 = v0.26 + card batch 3 (entry choices, other-scope entries, enter as a copy, chosen type/colour, tagged mana, hybrid mana, mana combinations, couldProduce, activateIf controls/opponents, faces and transform); 0.3.37: v0.26 = v0.25 + trigger events castSpell/becomesTapped/becomesTarget, trigger fields alone/by/entered, triggered addCounters (counter kind hone), chosen targets of any controller and players for triggered addCounters/damage, damage `source`, amount kind eventAmount, selector fields attachedBy/anyOf, ref triggerPlayer, condition `is`, controls with any selector and atLeast in interveningIf (card batch 2); 0.3.36: v0.25 = v0.24 + keyword abilities protection (from) and landwalk (walk), grantKeyword from/walk/cost, selector notSupertypes/commander (card batch 1); 0.3.31: v0.24 = v0.23 + preventDamage amount "all", condition turn in a replacement while; 0.3.30: v0.23 = v0.22 + effect node rollDice (activated, triggered), trigger event rollsDice, triggered damage to self; 0.3.29: v0.22 = v0.21 + effect flags optional / ifYouDid; 0.3.28: v0.21 = v0.20 + triggered attach with a chosen target (mode/stats at attachment); 0.3.27: 0.3.27: v0.20 = v0.19 + triggered createToken, createToken `abilities`, effect node sacrifice; 0.3.26: 0.3.26: v0.19 = v0.18 + trigger events blocks/becomesBlocked/isDealtDamage, trigger.orOn, pump in triggered abilities, keyword bushido with n; 0.3.25: v0.18 = v0.17 + amount kinds count/statOf implemented, new kinds greatest/total, pump power/toughness take an amount (computed amounts); 0.3.22: v0.17 = v0.16 + card field colors (204), counted cost amounts per/totalManaValue, appliesTo activated with keywordAbility/targeting, the ability-level self costModifier (W4), selector of ability, state attacking; 0.3.21: v0.16 = v0.15 + ability kind costModifier, card field costModifier, selector position costAffected with colors/anyColors (cost modifiers part 1); 0.3.16: v0.15 = v0.14 + effect node search, selector anySubtypes/name at position search (slice I); 0.3.14: v0.14 = v0.13 + selector anyTypes, trigger on firstMainPhase, spell targets targetArtifactOrCreatureYouControl, grantKeyword keywords (G1); 0.3.13: v0.13 = v0.12 + card field adventure, layout adventure implemented (F); 0.3.11: v0.12 = v0.11 + effect addManaIdentity (D1), createToken predefined + colors (D2); 0.3.10: v0.11 = v0.10 + replacement event entersBattlefield (self), instead enterTapped/enterUntapped/enterWithCounters, unless (C1); 0.3.8: v0.10 = v0.9 + trigger.combat, trigger.recipient (E2); 0.3.7: v0.9 = v0.8 + selector.token, trigger.oneOrMore (E1); 0.3.3: v0.8 = v0.7 with $defs/ability an anyOf (F1); 0.3.2: v0.7 = v0.6 + activated-ability effects (pump, grantKeyword, gainControl, addMana amount/orColors)
    public static string Supported => $"{SupportedMajor}.{SupportedMinor}";

    /// <summary>Every DSL version (MAJOR.MINOR) the loader accepts: exactly the
    /// versions that have a schema file (src/schema/card-dsl.vMAJOR.MINOR.json).
    /// A file's PATCH is tolerated and ignored. The last entry is Supported.
    /// Cutting a new schema version = one entry here (I13). Manifest key
    /// `dslAccepted`.</summary>
    public static readonly string[] Accepted = { "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8", "0.9", "0.10", "0.11", "0.12", "0.13", "0.14", "0.15", "0.16", "0.17", "0.18", "0.19", "0.20", "0.21", "0.22", "0.23", "0.24", "0.25", "0.26", "0.27", "0.28", "0.29", "0.30", "0.31", "0.32", "0.33", "0.34", "0.35", "0.36", "0.37", "0.38", "0.39", "0.40", "0.41", "0.42", "0.43", "0.44", "0.45", "0.46", "0.47", "0.48", "0.49", "0.50" };
    internal static readonly HashSet<string> AcceptedSet = new(Accepted, StringComparer.Ordinal);

    public static bool IsCompatible(string version, out string reason)
    {
        reason = "";
        if (string.IsNullOrWhiteSpace(version))
        {
            reason = "missing schemaVersion (need MAJOR.MINOR, e.g. \"0.1\")";
            return false;
        }
        var parts = version.Trim().Split('.');
        if (parts.Length < 2 || parts.Length > 3
            || !int.TryParse(parts[0], out int maj) || !int.TryParse(parts[1], out int min)
            || (parts.Length == 3 && !int.TryParse(parts[2], out _)))
        {
            reason = $"bad schemaVersion '{version}' (need MAJOR.MINOR, e.g. \"0.1\")";
            return false;
        }
        if (maj != SupportedMajor || min > SupportedMinor)
        {
            reason = $"schemaVersion '{version}' incompatible with engine DSL {Supported} (need MAJOR {SupportedMajor}, MINOR <= {SupportedMinor})";
            return false;
        }
        // 0.2.18: in range is not enough — the version must have a schema
        // behind it (I9). Rejects 0.0 and negative minors, which the range
        // rule alone used to accept.
        if (!AcceptedSet.Contains($"{maj}.{min}"))
        {
            reason = $"schemaVersion '{version}' not accepted by engine DSL {Supported} (no schema for {maj}.{min}; accepted: {string.Join(", ", Accepted)})";
            return false;
        }
        return true;
    }
}

/// <summary>
/// Single source of truth for the DSL closed vocabularies (spec §4-5).
/// The loader consults these tables when accepting cards, and DslCapabilities
/// serializes these same tables — never a hand-maintained copy — so the manifest
/// cannot drift from the interpreter. Tests pin the triangle: every implemented
/// node loads Supported, every defined-but-unimplemented node loads unsupported
/// naming the node, and every unknown value fails loudly.
/// </summary>
public static class DslVocabulary
{
    // Effect nodes the interpreter maps to engine primitives (loader dispatch arms).
    public static readonly string[] SpellEffectNodes = { "addCounters", "cantCast", "counter", "copyPermanent", "copySpell", "createToken", "damage", "destroy", "destroyAll", "draw", "gainLife", "grantKeyword", "loseLife", "moveZone", "pump" }; // 0.3.35: pump (v0.6+ node) // G1: grantKeyword (I: search is v0.15-only, V06Tables.SearchOnly)
    public static readonly string[] TriggerEffectNodes = { "moveZone", "addCounters", "addMana", "attach", "createToken", "damage", "destroy", "draw", "gainLife", "grantKeyword", "loseLife", "mustBlock", "pump", "rollDice", "sacrifice", "transform", "untap", "additionalCombatPhase", "castFromGraveyard", "tap" }; // 0.3.42: mustBlock, untap, additionalCombatPhase, castFromGraveyard (v0.28) // 0.3.38: transform (v0.27) // 0.3.37: addCounters (v0.26) // 0.3.36: destroy, grantKeyword (v0.25: trigger object / chosen target) // 0.3.30: rollDice (v0.23) // 0.3.28: attach (v0.21) // G1: addMana (uses the stack, 605.1b); 0.3.26: pump (self, v0.19 files only); 0.3.27: createToken, sacrifice (v0.20)
    public static readonly string[] ActivatedEffectNodes = { "addCounters", "addMana", "addManaIdentity", "attach", "castFree", "chooseSource", "createToken", "damage", "destroy", "draw", "exileTop", "gainControl", "gainLife", "grantKeyword", "loseLife", "preventDamage", "pump", "rollDice", "tap" }; // 0.3.42: chooseSource, preventDamage (v0.28, Opal-Eye) // 0.3.30: rollDice (v0.23); 0.3.36: tap (v0.25); 0.3.38: destroy (v0.27, §5)
    /// <summary>0.3.41 (O-39, walkthrough 2026-12-05 F1; 605.1a): can this effect move a card to or from a library? Read by the
    /// loader's mana-ability test. Every <see cref="CardEffect"/> is classified here (a new member throws until it is; the
    /// completeness test calls this for each). MoveZoneTo is true because its destination can be a library (it is targeted, so
    /// 605.1a's no-target condition already excludes it from mana abilities).</summary>
    public static bool EffectMovesLibraryCard(CardEffect effect) => effect switch
    {
        CardEffect.DrawCards => true,
        CardEffect.Search => (TestLibraryMoveAblation & 1) == 0, // 701.23: a card leaves the library
        CardEffect.MoveZoneTo => true,
        CardEffect.EffectList => true, // 0.3.46 (D81): a list may hold a moveZone (spells and triggers only; never a mana ability)
        CardEffect.None or CardEffect.DestroyTargetCreature or CardEffect.CounterTargetSpell or CardEffect.GainLife or CardEffect.DamageAny
            or CardEffect.LoseLife or CardEffect.CreateToken or CardEffect.AddCounters or CardEffect.CopyPermanent or CardEffect.CopySpell
            or CardEffect.DestroyAll or CardEffect.AddMana or CardEffect.Pump or CardEffect.GrantKeyword or CardEffect.RemoveKeyword or CardEffect.GainControl
            or CardEffect.Attach or CardEffect.Sacrifice or CardEffect.RollDice or CardEffect.AttachSourceTo or CardEffect.TapTarget
            or CardEffect.Transform or CardEffect.PreventDamageShield or CardEffect.RedirectNextDamage
            // 0.3.42 (batch 4): none moves a library card
            or CardEffect.MustBlock or CardEffect.CantCast or CardEffect.ExtraCombat or CardEffect.UntapTriggerObject or CardEffect.AttackingCopies
            or CardEffect.ExileMarkedTokens or CardEffect.AttachManyThenReflexive or CardEffect.CastFromGraveyard
            or CardEffect.Discard // 0.3.48: hand to graveyard
            or CardEffect.ReturnLinked // 0.3.49: exile to battlefield
            or CardEffect.SacrificeMade or CardEffect.ExileMade // D104: a token
            or CardEffect.Goad or CardEffect.NoCombatDamage // D105
            or CardEffect.GainLevel // D109
            or CardEffect.PlayExiled // D110: from exile
            or CardEffect.BecomeMonarch // D112
            or CardEffect.CopyOnStack or CardEffect.ChooseNewTargets // D116
            or CardEffect.RollToBarAttacks // D117
            or CardEffect.TaxAttacks // D118
            or CardEffect.BecomePrepared // D119
            or CardEffect.GrantAbility or CardEffect.ChangeTypes // D106
            or CardEffect.AdditionalLand // E8a
            or CardEffect.UntapTarget // D127
            or CardEffect.UntapGroup => false, // 0.3.51
        CardEffect.ChooseWord => false, // E8b (608.2d)
        CardEffect.PayMana => false, // E8b (118.12)
        CardEffect.WhenPaid => false, // E8b (603.12): its attach moves no card
        CardEffect.PutBackOnTop => true, // E8b (401.4)
        CardEffect.DestroyGroup => false, // E9b
        CardEffect.DoubleCounters or CardEffect.DiscardHand => false, // E10
        CardEffect.CounterStackItem => false, // ward: stack to graveyard
        CardEffect.Proliferate => false, // E9b
        CardEffect.LookTop => true, // E8b (701.20e)
        CardEffect.ExileTop => true, CardEffect.DelayedDamage => false, // D99
        CardEffect.CastFree => false, // D100: a hand card to the stack
        CardEffect.Scry => true, // 0.3.50 (701.22a): cards are put on the bottom of a library (conservative for 605.1a)
        _ => throw new ArgumentOutOfRangeException(nameof(effect), effect, "unclassified CardEffect: add it to EffectMovesLibraryCard"),
    };
    /// <summary>0.3.41 (D67, I24): does a triggered ability with this effect read a card the asking seat may not see, or use a
    /// random result? A combat preview leaves such an ability out (and names it). Every <see cref="CardEffect"/> is classified here
    /// (a new member throws until it is; the completeness test calls this for each). <paramref name="word"/> is the pump node's
    /// word, where "random" picks at random.</summary>
    public static bool ReadsHiddenOrRandom(CardEffect effect, string? word) => word == "random" || effect switch
    {
        CardEffect.DrawCards or CardEffect.Search or CardEffect.RollDice or CardEffect.RollToBarAttacks => true, // D117
        CardEffect.Discard => true, // 0.3.48 (D83): the player picks among cards in a hand (hidden from the other seats)
        CardEffect.PayMana => false, // E8b: mana and its sources are public
        CardEffect.WhenPaid => false, // E8b: an attach
        CardEffect.PutBackOnTop => true, // E8b: a hand
        CardEffect.DestroyGroup => false, // E9b: permanents are public
        CardEffect.CounterStackItem => false, // ward: the stack is public
        CardEffect.DoubleCounters => false, CardEffect.DiscardHand => true, // E10: counters are public, a hand is not
        CardEffect.Proliferate => false, // E9b: counters are public
        CardEffect.LookTop => true, // E8b: the top of a library
        CardEffect.CastFree or CardEffect.PlayExiled => true, // D100, D110: a hand or a face-down card, and a question about it
        CardEffect.ExileTop => true, CardEffect.DelayedDamage => false, // D99: the next cards; cards in exile are public
        CardEffect.ChooseWord => false, // E8b: reads nothing hidden (the options are the rules' own lists)
        CardEffect.Scry => true, // 0.3.50 (701.22a): the player looks at the top of their library (hidden from the other seats)
        CardEffect.None or CardEffect.DestroyTargetCreature or CardEffect.CounterTargetSpell or CardEffect.GainLife or CardEffect.DamageAny
            or CardEffect.LoseLife or CardEffect.CreateToken or CardEffect.AddCounters or CardEffect.CopyPermanent or CardEffect.CopySpell
            or CardEffect.DestroyAll or CardEffect.AddMana or CardEffect.Pump or CardEffect.GrantKeyword or CardEffect.RemoveKeyword or CardEffect.GainControl
            or CardEffect.Attach or CardEffect.Sacrifice or CardEffect.AttachSourceTo or CardEffect.TapTarget or CardEffect.Transform
            or CardEffect.MoveZoneTo or CardEffect.PreventDamageShield or CardEffect.RedirectNextDamage
            or CardEffect.EffectList // 0.3.46 (D81): the list node itself; the preview checks each listed effect (SandboxDropsTrigger)
            or CardEffect.MustBlock or CardEffect.CantCast or CardEffect.ExtraCombat or CardEffect.UntapTriggerObject or CardEffect.CastFromGraveyard or CardEffect.AttackingCopies or CardEffect.ExileMarkedTokens or CardEffect.AttachManyThenReflexive
            or CardEffect.ReturnLinked // 0.3.42; 0.3.49: ReturnLinked (exiled cards are public)
            or CardEffect.SacrificeMade or CardEffect.ExileMade // D104: a token is public
            or CardEffect.Goad or CardEffect.NoCombatDamage or CardEffect.GainLevel or CardEffect.BecomeMonarch or CardEffect.CopyOnStack or CardEffect.ChooseNewTargets or CardEffect.TaxAttacks or CardEffect.BecomePrepared // D119; D118; D116; D105, D109, D112: marks on a permanent or a player
            or CardEffect.GrantAbility or CardEffect.ChangeTypes // D106
            or CardEffect.AdditionalLand // E8a
            or CardEffect.UntapTarget // D127
            or CardEffect.UntapGroup => false, // 0.3.51
        _ => throw new ArgumentOutOfRangeException(nameof(effect), effect, "unclassified CardEffect: add it to ReadsHiddenOrRandom"),
    };
    /// <summary>TEST-ONLY (0.3.41): 1 = the table without Search (the 605.1a ablation). Never set by engine code.</summary>
    internal static int TestLibraryMoveAblation { get; set; }

    /// <summary>0.3.2: at most this many effects of one activated ability target (one target per ability in slice B).</summary>
    public const int ActivatedMaxTargetedEffects = 1;
    // 0.3.2: target words for the non-triple nodes (addMana: the activator; layer effects: the affected set).
    private static readonly Dictionary<string, string[]> ActivatedExtraTargets = new()
    {
        ["addMana"] = new[] { "you" },
        ["exileTop"] = new[] { "you" },        // D99: your library
        ["castFree"] = new[] { "you" },        // D100: you cast it
        ["rollDice"] = new[] { "you" },        // 0.3.30 (v0.23, 706): the ability's controller rolls
        ["addManaIdentity"] = new[] { "you" }, // D1 (0.12): one mana of any color in your commander's color identity (INT-7)
        ["attach"] = new[] { "targetCreatureYouControl" }, // AE: equip (702.6a), v0.6+ only
        ["gainControl"] = new[] { "targetCreature" },
        ["createToken"] = new[] { "you" },     // 0.3.53 (v0.36, E7a; 111.1, 602.2b): tokens under the ability's controller (The Lonely Mountain)
        ["chooseSource"] = new[] { "self" },   // 0.3.42 (v0.28, 609.7a): the redirect's recipient is the ability's source
        ["preventDamage"] = new[] { "self" },  // 0.3.42 (v0.28, 615.7): the shield's recipient is the ability's source
        ["tap"] = new[] { "targetCreature" }, // 0.3.36 (v0.25, 701.26a): Wrench's "tap target creature"
        ["grantKeyword"] = new[] { "creaturesYouControl", "self", "targetCreature" },
        ["pump"] = new[] { "creaturesYouControl", "self", "targetCreature" },
    };
    // 0.3.1 (slice B1): target words each non-mana activated effect node accepts. Derived from the spell triple table, so an
    // activated effect has exactly the shapes (and the resolution code) of the one-effect spell with the same node and word.
    // addMana keeps the legacy shape table (ActivatedShapes); mana abilities are slice B2.
    public static Dictionary<string, string[]> ActivatedTargets => _activatedTargets ??= ActivatedEffectNodes
        .ToDictionary(n => n, n => ActivatedExtraTargets.TryGetValue(n, out var x) ? x
            : SpellTriples.Where(t => t.Node == n && !SpellOnlyTargets.Contains(t.Target)).Select(t => t.Target).Distinct().OrderBy(y => y, StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
    // G1 (0.3.14): spell-only words before v0.27. 0.3.38 (v0.27, §5, ruling 41a321a Q6): the spell-only resolution is gone; the word is
    // an alias of the general "damage to each [selector]" shape, which every ability kind takes from v0.27 (manifest eachTarget,
    // aliases). This list only keeps a v0.26-or-earlier activated file's verdict (I13): the v0.27 path reaches the loader before it.
    private static readonly HashSet<string> SpellOnlyTargets = new(StringComparer.Ordinal) { "eachCreatureOpponentsControl" };
    private static Dictionary<string, string[]>? _activatedTargets; // lazy: SpellTriples is initialised below this line
    /// <summary>The spell-triple "targets" operand for an activated (node, word): the triple is unique per pair.</summary>
    public static string ActivatedSpellTargets(string node, string word) => SpellTriples.Single(t => t.Node == node && t.Target == word).Targets;
    // Cost kinds a non-mana activated ability may combine (each at most once), and the timing/limit/zone values implemented.
    public static readonly string[] ActivatedCostKinds = { "discard", "exert", LibraryDepth.ExileCost, "loyalty", "mana", "payLife", "removeCounters", "sacrifice", "tap", "untap" };
    /// <summary>The costs a keyword ability (equip) can have: all but loyalty (606.2; D107).</summary>
    public static readonly string[] KeywordCostKinds = ActivatedCostKinds.Where(k => k is not (Planeswalkers.CostKind or LibraryDepth.ExileCost)).ToArray();
    // Target words a triggered ability's effect node accepts (0.3.0: TryTrigger reads this table; the v0.6 tables project it).
    public static readonly Dictionary<string, string[]> TriggerShapes = new(StringComparer.Ordinal)
    {
        ["damage"] = new[] { "eachOpponent", "eachPlayer", "you" }, ["draw"] = new[] { "you" }, // (0.3.30: damage to self is TriggerShapesSince, v0.23 files only)
        ["rollDice"] = new[] { "you" },    // 0.3.30 (v0.23, 706)
        ["gainLife"] = new[] { "you" }, ["loseLife"] = new[] { "eachOpponent", "eachPlayer", "you" },
        ["addMana"] = new[] { "you" }, // G1
        ["pump"] = new[] { "self" },   // 0.3.26 (v0.19): "it gets +N/+N until end of turn" (bushido, 702.45a)
        ["createToken"] = new[] { "you" }, // 0.3.27 (v0.20): tokens under the ability's controller (111.2)
        ["sacrifice"] = new[] { "self" },  // 0.3.27 (v0.20): "sacrifice it" (701.21a)
        ["attach"] = new[] { "self" },     // 0.3.28 (v0.21): attach a chosen target to the source (its `to`; the attachment is the target)
    };
    // Full closed effect vocabulary from the schema (spec §4). Nodes here but in
    // no implemented table load as Supported=false with a reason (never silent).
    // Static-only layer nodes (setController/changeTypes/changeColors/grant/
    // remove/removeAll/definePT/setPT/modifyPT) are NOT one-shot effect nodes
    // and live only in the static tables below — they never appear here.
    public static readonly string[] DefinedEffectNodes =
        { "addCounters", "addMana", "copyPermanent", "copySpell", "counter", "createToken", "damage", "destroy", "destroyAll", "draw", "gainLife", "loseLife", "moveZone", "preventDamage", "rollDice", "skip" };

    public static readonly Dictionary<string, TriggerEvent> TriggerEventsByName = new(StringComparer.Ordinal)
    {
        ["entersBattlefield"] = TriggerEvent.EntersBattlefield,
        ["dies"] = TriggerEvent.Dies,
        ["leavesBattlefield"] = TriggerEvent.LeavesBattlefield,
        ["attacks"] = TriggerEvent.Attacks,
        ["dealsDamage"] = TriggerEvent.DealsDamage,
        ["upkeep"] = TriggerEvent.Upkeep,
        ["endStep"] = TriggerEvent.EndStep,
        ["draw"] = TriggerEvent.Draw,
        ["firstMainPhase"] = TriggerEvent.FirstMainPhase, // G1 (schema 0.14): "at the beginning of your first main phase"
        ["blocks"] = TriggerEvent.Blocks,                 // 0.3.26 (schema 0.19): 509.3a
        ["becomesBlocked"] = TriggerEvent.BecomesBlocked, // 0.3.26 (schema 0.19): 509.3c
        ["isDealtDamage"] = TriggerEvent.IsDealtDamage,   // 0.3.26 (schema 0.19): 603.2c, 603.2g
        ["rollsDice"] = TriggerEvent.RollsDice,           // 0.3.30 (schema 0.23): 706, once per roll instruction
        ["beginningOfCombat"] = TriggerEvent.BeginningOfCombat, // D104: 507.1
        [Unblocked.Event] = TriggerEvent.AttacksUnblocked, // D105: 509.3g
        ["gainsLife"] = TriggerEvent.GainsLife,           // E8b: 119.9
        ["leavesGraveyard"] = TriggerEvent.LeavesGraveyard, // E9a: 603.10a
        ["castSpell"] = TriggerEvent.CastSpell,           // 0.3.37 (schema 0.26): 601.2i
        ["becomesTapped"] = TriggerEvent.BecomesTapped,   // 0.3.37 (schema 0.26): 603.2e
        ["becomesTarget"] = TriggerEvent.BecomesTarget,   // 0.3.37 (schema 0.26): 601.2i, 602.2b, 603.3d
    };
    /// <summary>0.3.26: trigger events, effect nodes and keywords that exist from a later schema MINOR only (the v0.6 tables gate
    /// them with valuesSince; the pre-0.6 loader never accepts them).</summary>
    public static readonly Dictionary<string, string> TriggerEventsSince = new(StringComparer.Ordinal)
    { ["becomesBlocked"] = "0.19", ["blocks"] = "0.19", ["firstMainPhase"] = "0.14", ["isDealtDamage"] = "0.19", ["rollsDice"] = "0.23",
      ["becomesTapped"] = Batch2Since, ["becomesTarget"] = Batch2Since, ["castSpell"] = Batch2Since, ["gainsLife"] = Batch8bSince, ["leavesGraveyard"] = Batch9aSince, ["beginningOfCombat"] = CopyTokens.Since, [Unblocked.Event] = Unblocked.Since }; // 0.3.37
    /// <summary>0.3.30: a trigger effect (node, target word) that exists from a later schema MINOR only: older files keep the verdict they
    /// had (Constraint, "not an implemented shape"). Manifest `triggerShapesSince`.</summary>
    public static readonly Dictionary<string, string> TriggerShapesSince = new(StringComparer.Ordinal)
        { ["damage.self"] = "0.23", ["destroy.triggerObject"] = Batch1Since, ["grantKeyword.triggerObject"] = Batch1Since, ["grantKeyword.chosenTarget"] = Batch1Since, // 0.3.36
          ["addCounters.self"] = Batch2Since, ["addCounters.triggerObject"] = Batch2Since, ["addCounters.equippedCreature"] = Batch2Since, ["pump.triggerObject"] = Batch2Since, ["damage.triggerPlayer"] = Batch2Since, // 0.3.37
          ["transform.self"] = Batch3Since, // 0.3.38 (§4, D73)
          ["attach.triggerObject"] = Batch7aSince, // 0.3.53 (v0.36, E7a): "attach this Equipment to it"
        ["exileTop.you"] = Batch11Since, // D99
        ["castFree.you"] = Batch12Since, // D100
        ["scry.you"] = Batch6a4Since, // 0.3.50 (v0.34; 701.22a): "scry N" as a triggered ability's one effect (a list of one)
          ["damage.targetCreature"] = Batch3Since, ["damage.targetAny"] = Batch3Since, // 0.3.38 (§7.2, K3; 115.4): a triggered damage's chosen target by its word
          ["mustBlock.targetCreature"] = Batch4Since, ["untap.triggerObject"] = Batch4Since,
          ["destroy.targetPermanent"] = Batch6aSince, ["destroy.targetArtifact"] = Batch6aSince, ["destroy.targetEnchantment"] = Batch6aSince }; // 0.3.47 (v0.31, E6a) // 0.3.42 (§3, D78; 509.1c): Grappling Hook's chosen blocker
    public const string TriggerOrOnSince = "0.19";      // 0.3.26: trigger.orOn
    public const string TriggeredPumpSince = "0.19";    // 0.3.26: pump in a triggered ability
    public const string BushidoSince = "0.19";          // 0.3.26: keyword ability bushido N (702.45)
    public const string TokenAbilitiesSince = "0.20";   // 0.3.27: createToken `abilities` (111.3), triggered createToken, effect sacrifice
    public const string DiceSince = "0.23";             // 0.3.30: rollDice (706), rollsDice, a triggered damage to itself
    public const string OptionalSince = "0.22";         // 0.3.29: effect flags optional ("you may") and ifYouDid ("if you do")
    public const string Batch4Since = "0.28";           // 0.3.42: card batch 4 (damage stages, attack costs, block requirements, can't cast, extra combat)
    public const int Batch4Minor = 28;
    public const string Batch5Since = "0.29";           // 0.3.45: card batch 5 (computed and filtered statics, effect lists, if you do / if you don't)
    public const int Batch5Minor = 29;
    /// <summary>0.3.46 (v0.30, D81): the effects (node.word) a spell's or triggered ability's effect list implements, at most
    /// EffectListMax effects, one of them targeted (a spell's). Manifest key `v06.effectLists` (I12).</summary>
    public static readonly Dictionary<string, string[]> EffectListShapes = new(StringComparer.Ordinal)
    {
        ["spell"] = new[] { "createToken.targetController", "createToken.you", "damage.targetAny", "destroy.targetCreature", "destroy.targetPermanent", "discard.you", "draw.you", "gainLife.targetController", "gainLife.you", "loseLife.you", "moveZone.targetCreature", "moveZone.targetCreatureYouControl", "moveZone.movedByPreviousEffect", "scry.you", "exileTop.you",
            // 0.3.51 (v0.35, E6b; 611.2a, 611.2c): spell continuous effects on the spell's target or on a group, untap a group, Rile's damage, a roll
            "damage.targetCreatureYouControl", "grantKeyword.group", "grantKeyword.targetArtifactOrCreature", "grantKeyword.targetArtifactOrCreatureYouControl", "grantKeyword.targetCreature",
            "grantKeyword.targetCreatureYouControl", "grantKeyword.targetPermanent", "pump.group", "pump.targetCreature", "pump.targetCreatureYouControl", "pump.targetPermanent", "rollDice.you", "untap.group",
            "additionalLand.you", // E8a row 8 (305.2): Explore
            "castFree.you", // D100
            "search.targetController",
            "destroy.targetArtifact", "destroy.targetEnchantment", // as a mode or in a list (700.2)
            "choose.you", "addCounters.targetCreature", "addCounters.targetCreatureYouControl" }, // E8b (608.2c-d) // 0.3.53 (v0.36, E7a): Path to Exile // 0.3.50: scry (v0.34) // 0.3.49: blinks (v0.33) // 0.3.48: createToken, destroy.targetPermanent, discard
        ["triggered"] = new[] { "discard.you", "draw.you", "gainLife.you", "loseLife.you", "sacrifice.self", "scry.you", "pump.triggerObject", "rollDice.you",
            "addCounters.target", "damage.target", "grantKeyword.target", "pump.target", "tap.target",
            "destroy.group", // E9b (701.8)
            "exileTop.you", "delayed.you", // D99
            "castFree.you", // D100
            "choose.you", "createToken.you", "lookTop.you", "pay.you", "reflexive.you" }, // E8b (608.2c-d) // 0.3.53 (v0.36, E7a, D87): "target" = the ability's one chosen target (603.3d) // 0.3.48: discard; 0.3.50: scry (v0.34); 0.3.51: pump.triggerObject, rollDice.you (v0.35, Strength-Testing Hammer)
    };
    /// <summary>0.3.46: the spell `targets` a targeted list effect needs (manifest `v06.effectLists.spellTargets`); "its controller"
    /// (gainLife.targetController) is the controller of the spell's creature target (INT-48).</summary>
    public static readonly Dictionary<string, string> EffectListSpellTargets = new(StringComparer.Ordinal)
    {
        ["destroy.targetArtifact"] = "targetArtifact", ["destroy.targetEnchantment"] = "targetEnchantment",
        ["damage.targetAny"] = "targetAny", ["destroy.targetCreature"] = "targetCreature", ["destroy.targetPermanent"] = "targetPermanent", // 0.3.48
        ["createToken.targetController"] = "targetPermanent", // 0.3.48 (Beast Within): the controller of the spell's permanent target (INT-48)
        ["gainLife.targetController"] = "targetCreature", ["moveZone.targetCreature"] = "targetCreature",
        ["moveZone.targetCreatureYouControl"] = "targetCreatureYouControl", // 0.3.49 (v0.33, D84): Cloudshift, Eerie Interlude
        // 0.3.51 (v0.35, E6b): "it" / "that creature" in a list is the spell's one target; every effect naming it names the spell's word.
        ["damage.targetCreatureYouControl"] = "targetCreatureYouControl", ["grantKeyword.targetArtifactOrCreature"] = "targetArtifactOrCreature",
        ["grantKeyword.targetArtifactOrCreatureYouControl"] = "targetArtifactOrCreatureYouControl", ["grantKeyword.targetCreature"] = "targetCreature",
        ["grantKeyword.targetCreatureYouControl"] = "targetCreatureYouControl", ["grantKeyword.targetPermanent"] = "targetPermanent",
        ["addCounters.targetCreature"] = "targetCreature", ["addCounters.targetCreatureYouControl"] = "targetCreatureYouControl", // E8b
        ["pump.targetCreature"] = "targetCreature", ["pump.targetCreatureYouControl"] = "targetCreatureYouControl", ["pump.targetPermanent"] = "targetPermanent",
    };
    /// <summary>0.3.53 (v0.36, E7a; 608.2h): the spell `targets` a list's search by "its controller" may follow: one permanent target.
    /// Manifest `v06.effectLists.searchTargets`.</summary>
    public static readonly string[] SearchControllerTargets = { "targetArtifact", "targetCreature", "targetEnchantment", "targetPermanent" };
    /// <summary>0.3.51 (v0.35, E6b): the list lengths and the MINOR each is accepted from (manifest `v06.effectLists.lengthsSince`): 2 since
    /// v0.30 (D81), 3 since v0.35 (Rile: damage, grant, draw). A one-effect spell is a list of one only for the shapes in
    /// EffectListSingles.</summary>
    public static readonly Dictionary<int, string> EffectListLengthsSince = new() { [2] = Batch5bSince, [3] = "0.35" };
    public static int EffectListMaxAt(int minor) => EffectListLengthsSince.Where(kv => int.Parse(kv.Value.Split('.')[1]) <= minor).Select(kv => kv.Key).DefaultIfEmpty(0).Max();
    /// <summary>0.3.51 (v0.35, E6b): the shapes a one-effect spell runs as a list of one (no legacy spell triple says them): a group
    /// ("permanents you control gain ...", "untap all creatures you control") or a target word the triples don't have. Manifest
    /// `v06.effectLists.singles` (since `singlesSince`).</summary>
    public static readonly Dictionary<string, string[]> EffectListSingles = new(StringComparer.Ordinal)
    {
        ["spell"] = new[] { "grantKeyword.group", "grantKeyword.targetArtifactOrCreature", "grantKeyword.targetCreatureYouControl", "grantKeyword.targetPermanent",
            "pump.group", "pump.targetCreatureYouControl", "rollDice.you", "scry.you", "untap.group", "additionalLand.you", "exileTop.you", "castFree.you" },
    };
    /// <summary>0.3.51 (v0.35, E6b): from this MINOR, several effects of a list may name the spell's one target (they share it: one target
    /// is chosen, 601.2c); before it, at most one effect of a list names a target. Manifest `v06.effectLists.sameTargetSince`.</summary>
    public const string EffectListSameTargetSince = "0.35";
    /// <summary>0.3.51 (v0.35, E6b; 611.2c): the effect nodes a spell may apply to a group of permanents (`{of: permanent, mode: each}`
    /// with the fields SpellGroupFields), the set read once as the effect begins. Manifest `v06.spellGroups`.</summary>
    public static readonly string[] SpellGroupNodes = { "grantKeyword", "pump", "untap" };
    /// <summary>E9b (701.8a-b): the fields of a triggered "destroy all [group]" (manifest `v06.destroyGroup`).</summary>
    public static readonly string[] DestroyGroupFields = { "anyTypes", "controller", "mode", "of", "other", "subtypes", "token", "types" };
    public static readonly string[] SpellGroupFields = { "colors", "controller", "mode", "of", "subtypes", "types" };
    public const int EffectListMax = 2;
    public const string Batch6aSince = "0.31";          // 0.3.47: card batch 6a part 1 (destroy any permanent type by target word)
    public const int Batch6aMinor = 31;
    public const string Batch6a2Since = "0.32";         // 0.3.48: card batch 6a part 2 (discard as a cost and an effect, chosen objects, tokens in lists)
    public const int Batch6a2Minor = 32;
    public const string Batch6a3Since = "0.33";         // 0.3.49: card batch 6a part 3 (zone returns, blinks, delayed return, linked exile; D84)
    public const int Batch6a3Minor = 33;
    public const string Batch6a4Since = "0.34";         // 0.3.50: card batch 6a part 4 (scry, 701.22)
    public const int Batch6a4Minor = 34;
    public const string Batch7aSince = "0.36";          // 0.3.53: E7a (triggers and abilities that do one more thing; D87)
    public const string Batch8aSince = "0.38";          // 0.3.55: E8a (storied, gated and token statics, permissions, additional lands; D89)
    public const int Batch8aMinor = 38;
    public const string Batch6bSince = "0.35";          // 0.3.51: card batch 6b (spell continuous effects, effect conditions, dice results tables; D86)
    public const int Batch6bMinor = 35;
    public const string Batch7bSince = "0.37";          // 0.3.54: E7b (chosen type, named counters, counted bonuses, keywords removed, cast or copy; D88)
    public const string Batch9aSince = "0.40";          // 0.3.57: E9a (equip and casting costs; D91)
    public const string Batch9bSince = "0.41";          // 0.3.58: E9b (triggers and mass effects; D92)
    public const string Batch10Since = "0.42";          // 0.3.59: E10 (mana, dice and counted amounts; D93)
    public const string TargetArtifactOrEnchantment = "targetArtifactOrEnchantment";
    public const string TargetCreatureYouDontControl = "targetCreatureYouDontControl"; // D101
    public const string TargetArtifactEnchantmentOrTappedCreature = "targetArtifactEnchantmentOrTappedCreature"; // D108
    /// <summary>D101: a search by the last controllers of what the list exiled, one card for each ("for each creature exiled this way, its controller ..."); only in the shapes that say it.</summary>
    public const string ExiledControllers = "exiledControllers";
    /// <summary>D101 (118.9): "you may pay {X} rather than pay the mana cost for [spells] you cast, where X is that spell's mana value".</summary>
    public const string CastForManaValue = "castForManaValue";
    public const string Batch13Since = "0.45";          // 0.3.69: mana in any combination of colours (D102), {X} payments, Equipment for some creatures, counted entry counters (D103); token copies (D104)
    public const string Batch14Since = "0.46";          // 0.3.71: goad, "isn't blocked", "assigns no combat damage", "when you do" after a token (D105); 0.3.72: changeling, riot, cantBeCountered, Sensei Golden-Tail (D106)
    public const string Batch18Since = "0.50";          // 0.3.91: one effect on any permanent a card can describe (D127)
    public const string Batch17Since = "0.49";          // 0.3.80: "attacks each combat if able", a roll of every player that bars attacks (D117); 0.3.81: Sagas (D118); 0.3.82: prepare spells (D119)
    public const string Batch16Since = "0.48";          // 0.3.79: copies of anything on the stack, new targets, a number added to a roll (D116)
    public const string Batch15Since = "0.47";          // 0.3.77: the monarch (D112), casts from the graveyard with a finality counter (D113), sneak (D114)
    public const string Batch12Since = "0.44";          // 0.3.66: casting while resolving (D100)
    public const string Batch11Since = "0.43";          // 0.3.61: modes and gift (D95)
    public static int MinorOf(string since) => int.Parse(since.Split('.')[1], System.Globalization.CultureInfo.InvariantCulture);
    /// <summary>115.2: "target card from a graveyard", any player's unless the target's selector says whose.</summary>
    public const string TargetCardInGraveyard = "targetCardInGraveyard";
    public const string Batch8bSince = "0.39";          // 0.3.56: E8b (top of library, payment on resolution, a word chosen as it resolves; D90)
    /// <summary>E8b: a list shape one ability kind takes from a later MINOR than the others (`kind:node.word`; manifest `v06.effectLists.shapesSince`).</summary>
    public const string TriggeredTokenShape = "triggered:createToken.you";
    /// <summary>The MINOR a list shape exists from in this ability kind, or null (since lists do).</summary>
    public static string? EffectListShapeSince(string kind, string shape) => EffectListShapesSince.GetValueOrDefault(kind + ":" + shape) ?? EffectListShapesSince.GetValueOrDefault(shape);
    /// <summary>0.3.48 (v0.32, D83): effect-list shapes that exist from a later schema MINOR only (manifest `v06.effectLists.shapesSince`).</summary>
    public static readonly Dictionary<string, string> EffectListShapesSince = new(StringComparer.Ordinal)
    {
        ["destroy.group"] = Batch9bSince, // E9b
        ["exileTop.you"] = Batch11Since, ["delayed.you"] = Batch11Since, // D99
        ["castFree.you"] = Batch12Since, // D100
        ["destroy.targetArtifact"] = Batch11Since, ["destroy.targetEnchantment"] = Batch11Since,
        [TriggeredTokenShape] = Batch8bSince, ["choose.you"] = Batch8bSince, ["lookTop.you"] = Batch8bSince, ["pay.you"] = Batch8bSince, ["reflexive.you"] = Batch8bSince, ["addCounters.targetCreature"] = Batch8bSince, ["addCounters.targetCreatureYouControl"] = Batch8bSince, // E8b
        ["destroy.targetPermanent"] = Batch6a2Since, ["createToken.you"] = Batch6a2Since, ["createToken.targetController"] = Batch6a2Since,
        ["discard.you"] = Batch6a2Since,
        ["moveZone.targetCreatureYouControl"] = Batch6a3Since, ["moveZone.movedByPreviousEffect"] = Batch6a3Since, // 0.3.49 (v0.33, D84)
        ["scry.you"] = Batch6a4Since, // 0.3.50 (v0.34; 701.22a)
        ["damage.targetCreatureYouControl"] = "0.35", ["grantKeyword.group"] = "0.35", ["grantKeyword.targetArtifactOrCreature"] = "0.35", // 0.3.51 (v0.35, E6b)
        ["grantKeyword.targetArtifactOrCreatureYouControl"] = "0.35", ["grantKeyword.targetCreature"] = "0.35", ["grantKeyword.targetCreatureYouControl"] = "0.35",
        ["grantKeyword.targetPermanent"] = "0.35", ["pump.group"] = "0.35", ["pump.targetCreature"] = "0.35", ["pump.targetCreatureYouControl"] = "0.35",
        ["pump.targetPermanent"] = "0.35", ["rollDice.you"] = "0.35", ["untap.group"] = "0.35", ["pump.triggerObject"] = "0.35",
        ["addCounters.target"] = Batch7aSince, ["damage.target"] = Batch7aSince, ["grantKeyword.target"] = Batch7aSince, ["pump.target"] = Batch7aSince, // 0.3.53 (v0.36, E7a)
        ["tap.target"] = Batch7aSince, ["search.targetController"] = Batch7aSince,
        ["additionalLand.you"] = Batch8aSince, // E8a row 8
    };
    /// <summary>0.3.47 (v0.31): target words that exist from a later schema MINOR only (a file before it keeps its verdict: no engine
    /// shape). Manifest key `v06.targetWordsSince`.</summary>
    public static readonly Dictionary<string, string> TargetWordsSince = new(StringComparer.Ordinal)
        { ["targetPermanent"] = Batch6aSince, ["targetArtifact"] = Batch6aSince, ["targetEnchantment"] = Batch6aSince, ["movedByPreviousEffect"] = Batch6a3Since, // 0.3.49
          [TargetCreatureYouDontControl] = Batch12Since, // D101
          [TargetArtifactEnchantmentOrTappedCreature] = Batch14Since, // D108
          [TargetArtifactOrEnchantment] = Batch11Since, // D96: "artifacts and/or enchantments"
          ["targetArtifactOrCreature"] = "0.35" }; // 0.3.51 (v0.35, E6b): Loran's Escape (any controller)
    public const string Batch5bSince = "0.30";          // 0.3.46: card batch 5 part 2 (effect lists in spells and triggers, if you don't, its controller)
    public const int Batch5bMinor = 30;
    public const string Batch3Since = "0.27";           // 0.3.38: card batch 3 (lands and entering: entry choices, tagged and hybrid mana, faces)
    public const int Batch3Minor = 27;
    public const string Batch2Since = "0.26";           // 0.3.37: card batch 2 (cast/tapped/target triggers, counters from triggers incl. hone, trigger targets, conditions)
    public const string Batch1Since = "0.25";           // 0.3.36: card batch 1 (protection, landwalk, granted ward, static conditions, equip qualities, granted abilities)
    /// <summary>0.3.37 (ruling 6233943 §9 Q4, D70, H3): keyword values from a later schema MINOR, wherever a keyword is named in a v0.6+
    /// file (card `keywords`, grants, token keywords, selector `keywords`); Vocabulary before it. shroud and cant_be_blocked are
    /// retro-gated at 0.25 (they came with card batch 1); every new keyword gets an entry here (manifest `keywordsSince`).</summary>
    public static readonly Dictionary<string, string> KeywordsSince = new(StringComparer.Ordinal) { ["cant_be_blocked"] = Batch1Since, ["shroud"] = Batch1Since, ["storied"] = Batch8aSince, [MtgEngine.Keywords.Convoke] = Batch11Since, [MtgEngine.Keywords.Improvise] = Batch11Since, [MtgEngine.Keywords.Changeling] = Batch14Since, [MtgEngine.Keywords.Riot] = Batch14Since };
    public static readonly string[] ParamKeywords = { "landwalk", "protection" }; // 0.3.36: keyword abilities with a parameter (from / walk)
    public static readonly string[] ProtectionQualities = { "colorsOutsideCommanderIdentity" }; // 0.3.36 (702.16h): `from.quality`
    /// <summary>0.3.36: a keyword the card/static layer accepts: a plain name, or (v0.6+ only) a canonical parameterised form made by the
    /// reducer: protection:&lt;W|U|B|R|G&gt;, protection:outsideCommanderIdentity, landwalk:&lt;selector JSON&gt;, ward:&lt;mana&gt;.</summary>
    public static bool IsKeyword(string kw, bool v06Words)
    {
        if (KeywordSet.Contains(kw)) return true;
        if (!v06Words) return false;
        if (kw == MtgEngine.Keywords.ProtectionOutsideCommanderIdentity) return true;
        if (kw.StartsWith(MtgEngine.Keywords.ProtectionPrefix, StringComparison.Ordinal)) return kw.Length == MtgEngine.Keywords.ProtectionPrefix.Length + 1 && "WUBRG".Contains(kw[^1]);
        if (kw.StartsWith(MtgEngine.Keywords.LandwalkPrefix, StringComparison.Ordinal)) return kw.Length > MtgEngine.Keywords.LandwalkPrefix.Length + 1;
        if (kw.StartsWith(MtgEngine.Keywords.WardPrefix, StringComparison.Ordinal)) { try { return !ManaCost.Parse(kw.Substring(MtgEngine.Keywords.WardPrefix.Length)).HasPhyrexian; } catch { return false; } } // 0.3.42: no Phyrexian ward
        return false;
    }
    public const string TriggerTargetSince = "0.21";    // 0.3.28: a triggered ability's chosen target (603.3d): triggered attach, mode/stats at attachment
    /// <summary>0.3.31 (v0.24, ruling 767b7d2): a replacement's preventDamage `amount` word "all" (615.1a: the whole event, never
    /// counted) and the condition `turn` in a replacement's `while` (the gate, read at the event; 615.1, I23). Older files keep their
    /// verdicts (the loader names the version). Manifest key `prevention` is these tables serialized (I12).</summary>
    public const string PreventionSince = "0.24";
    public static readonly string[] PreventAmountWords = { "all" };
    public static readonly string[] ReplacementGateConditions = { "controls", "controlsCommander", "turn" }; // replacement `while` (statics: controls/controlsCommander)
    public static readonly string[] TurnWhose = { "opponent", "you" };
    public static readonly string[] TurnGateEvents = { "damage" };
    /// <summary>0.3.31 (ruling 767b7d2): what a delayed trigger (`delayUntil`) cannot carry yet: DelayedTrigger has no slot for these
    /// effects' specs or for the "you may" flag, so the loader names each as Unimplemented. Manifest key `delayedTriggers` (I12); the
    /// loader's rejections are pinned against this table (DelayedLimitTests).</summary>
    public static readonly string[] DelayedEffectsNotImplemented = { "addMana", "attach", "createToken", "pump", "rollDice", "sacrifice", "search" };
    public static readonly string[] DelayedFlagsNotImplemented = { "optional" }; // the `turn` gate is built for damage replacements only (others: O-33)
    // Object-scoped trigger events require scope "self" (CR 603); the rest allow self/you/each.
    public static readonly string[] SelfScopedTriggerEvents =
        { "attacks", Unblocked.Event, "becomesBlocked", "becomesTapped", "becomesTarget", "blocks", "dealsDamage", "dies", "entersBattlefield", "isDealtDamage", "leavesBattlefield" }; // D105: + attacksUnblocked // 0.3.26: + blocks, becomesBlocked, isDealtDamage; 0.3.37: + becomesTapped, becomesTarget
    public static readonly string[] TriggerScopes = { "each", "self", "you" };
    // Effects allowed per ability kind (the loader's "exactly 1 effect" checks read this).
    public static readonly (string Kind, int Count)[] EffectsPerAbility = { ("activated", 2), ("spell", 1), ("trigger", 1) }; // 0.3.2: activated = at most 2 (painland)
    public static int EffectsFor(string kind) => EffectsPerAbility.First(e => e.Kind == kind).Count;
    // Activated-ability shapes the loader accepts (cost kind + effect node + effect target); read by TryLandMana.
    public static readonly (string Cost, string Node, string Target)[] ActivatedShapes = { ("tap", "addMana", "you") };
    // Ward: cost kinds accepted and how many ward abilities one card may carry; read by TryWard and the multi-ward check.
    public static readonly string[] WardCostKinds = { "mana" };
    public const int WardMaxPerCard = 1;

    // 0.3.21 (schema v0.16, walkthrough 2026-11-28-cost-modifiers §5/§6): cost modifiers, part 1. Properties, not fields: V06Tables
    // reads them while it builds, whatever the static initialization order. Manifest keys `costModifiers` and v06 (I12).
    public static string[] CostModifierPositions => new[] { "self", "static" };
    public static string[] CostModifierAppliesToDefined => new[] { "activated", "spell" };
    public static string[] CostModifierAppliesTo => new[] { "activated", "spell" }; // implemented (0.3.22: activated)
    public static string[] CostModifierDirections => new[] { "increase", "reduce" };
    public static string[] CostModifierAmountKinds => new[] { "mana", "per", "totalManaValue" }; // implemented (0.3.22: per, totalManaValue)
    public static string[] CostModifierKeywords => new[] { "equip" };            // 0.3.22: `keywordAbility` (702.6)
    public static string[] CostModifierAmountKindsDefined => new[] { "mana", "per", "totalManaValue" };
    public static string[] CostModifierTurns => new[] { "any", "casterTurn", "notCasterTurn" };
    public static string[] CostModifierAffectedFields => new[] { "anyColors", "anySubtypes", "anyTypes", "colors", "controller", "notSubtypes", "notTypes", "of", "subtypes", "types" };
    public const bool CostReductionGenericOnly = true;                           // part 1: 118.7b-d (coloured reductions) not implemented
    public static string[] ManaCostUnimplementedSymbols => new[] { "X" };         // W5 (107.3a): ManaCost has no X
    // Top-level card keys that make a card unsupported when present; read by the loader (reason text is the loader's).
    public static readonly string[] UnsupportedCardKeys = { "faces", "modes" }; // 0.3.38: `faces` is the slot of layout dfc from 0.27 (manifest v06.dfc: a dfc card is split into its faces first); anywhere else unsupported
    // Card types the loader accepts. The loader and the v0.6 checker read this table, and the manifest "cardTypes" key is this
    // table (I12). Enchantment (T1, ruling 669541a): Aura and the rule-carrying subtypes are rejected by name (UnimplementedSubtypes).
    public static readonly string[] CardTypeNames = { "Creature", "Land", "Instant", "Sorcery", "Enchantment", "Artifact" };
    // 0.3.33 (ruling 5d9d7e3, CR 300.2, 110.4): a card is the set of its types, no main type. Any non-empty set (a type written twice counts once) of
    // the combinable types loads (Artifact Creature, Artifact Land, Land Creature, ...); Instant and Sorcery stand alone (every
    // printed card combining them with another type is Kindred, 308.1, not implemented). Manifest `v06.cardTypeSets` (I12).
    public static readonly string[] CombinableCardTypes = { "Artifact", "Creature", "Enchantment", "Land" };
    public static readonly string[] AloneCardTypes = { "Instant", "Sorcery" };
    /// <summary>0.3.33: why a card's type list is not an implemented type set (null = it is). Unknown names are the caller's
    /// (Vocabulary). The list is read as a set: a type written twice names it once (as before 0.3.33, when ["Sorcery","Sorcery"]
    /// loaded as a sorcery; rejecting it would move verdicts the compiler has pinned). <paramref name="structural"/> is kept for
    /// callers and is always false.</summary>
    public static string? TypeSetProblem(IReadOnlyList<string> types, StringComparer cmp, out bool structural)
    {
        structural = false;
        types = types.Distinct(cmp).ToList();
        if (types.Count > 1 && types.Any(t => AloneCardTypes.Contains(t, cmp)))
            return $"type set [{string.Join(", ", types)}] not implemented: Instant and Sorcery stand alone (Kindred, 308.1, is not implemented)";
        return null;
    }
    // Supertypes the loader accepts (read by the loader; manifest "supertypes").
    public static readonly string[] Supertypes = { "Basic", "Legendary" };

    public static readonly string[] Costs = { "mana", "tap" };
    public static readonly string[] Conditions = { "controls", "controlsCommander" };
    // delayUntil steps the interpreter schedules (durations slice: endStep + upkeep).
    public static readonly string[] DelaySteps = { "endStep", "upkeep" };
    public static readonly string[] DefinedDelaySteps = { "endStep", "upkeep" };
    public static readonly string[] Durations = { "indefinite", "untilEndOfTurn", "whileSourceRemains", "asLongAs" };
    public static readonly string[] DefinedDurations = { "indefinite", "untilEndOfTurn", "whileSourceRemains", "asLongAs" };
    // Live dispatch names (modifyPT only): the v0.1 "pump" spelling is a loader
    // parsing alias (validated under legacy rules, normalized to modifyPT in
    // TryStatic) and deliberately NOT a capability — the manifest reports what
    // the engine dispatches, not what old files happen to spell. (Schema
    // card-dsl.v0.2.json still lists "pump" so old files validate; pre-0.2.9
    // logs still carry Node="pump" entries, which the layer-7c read path folds
    // — see EffectHooks.LayeredPT.)
    public static readonly string[] StaticEffects = { "setController", "changeTypes", "changeColors", "grantKeyword", "grantAbility", "removeKeyword", "removeAllAbilities", "definePT", "setPT", "modifyPT" }; // 0.3.36: grantAbility (layer 6, 613.1f)
    // v0.2 layer-mapped static nodes (spec §1a), implemented with the layer engine.
    // "pump" is intentionally absent here too (no "defined but unimplemented"
    // middle state): it is not a distinct node, just an old spelling of modifyPT.
    public static readonly string[] DefinedStaticEffects =
        { "setController", "changeTypes", "changeColors", "grantKeyword", "grantAbility", "removeKeyword", "removeAllAbilities", "definePT", "setPT", "modifyPT" };
    public static readonly string[] StaticTargets = { "otherCreaturesYouControl", "creaturesYouControl", "eachCreature" };
    /// <summary>0.3.42 (v0.28, D77): static nodes that change a game rule and have no layer (Dsl.TryRuleStatic; RuleStaticDef).</summary>
    public static readonly string[] RuleStaticNodes = { "attackCost", "cantCast", "noMaximumHandSize", "castAsThoughFlash", CastForManaValue, "extraTrigger", "freeFirstEquip", "equipAtInstantSpeed", LegendRule.Node, CantBeCountered.Node, WholeStatics.AttackLimit, WholeStatics.LoyaltyAtInstantSpeed, WholeStatics.ExtraDice, LibraryTop.See, LibraryTop.Cast, GraveyardStatic.Node, AttackDuties.IfAble }; // D110: the two before the last, D113: the last; 0.3.42 (D77): cantCast (§4, Rule of Law); noMaximumHandSize (§8, Reliquary Tower)
    // Every (effect node, effect target, spell targets) shape a spell effect may take. TrySpellEffect
    // consults this table before dispatching (parameter guards stay in the switch); the manifest
    // "spellTriples" key is this table (I12). "you"/"eachOpponent"/"eachPlayer" are the fixed player sets.
    public static readonly (string Node, string Target, string Targets)[] SpellTriples = BuildSpellTriples();
    private static (string, string, string)[] BuildSpellTriples()
    {
        var l = new List<(string, string, string)>
        {
            ("draw", "you", "none"), ("gainLife", "you", "none"),
            ("destroy", "targetCreature", "targetCreature"), ("counter", "targetSpell", "targetSpell"),
            // 0.3.47 (v0.31, E6a; 701.8a): destroy of any permanent type, by target word (spell triples gate the shapes; v0.31 gates the words).
            ("destroy", "targetPermanent", "targetPermanent"), ("destroy", "targetArtifact", "targetArtifact"), ("destroy", "targetEnchantment", "targetEnchantment"),
            ("destroyAll", "eachCreature", "none"), ("addCounters", "targetCreature", "targetCreature"),
            ("moveZone", "targetCreature", "targetCreature"), ("copySpell", "targetSpell", "targetSpell"),
            ("copyPermanent", "targetCreature", "targetCreature"),
            // G1 (0.3.14): Easy Pickings (a set, not a target) and Concerted Care.
            ("damage", EachCreatureOpponentsControl, "none"),
            ("grantKeyword", TargetArtifactOrCreatureYouControl, TargetArtifactOrCreatureYouControl),
            // 0.3.35 (ruling deb93ed-card-pool; 611.2c): "target creature gains <keyword> / gets +N/+M until end of turn".
            ("grantKeyword", "targetCreature", "targetCreature"), ("pump", "targetCreature", "targetCreature"),
        };
        foreach (var n in new[] { "damage", "loseLife" })
        {
            foreach (var t in new[] { "targetCreature", "targetAny", "targetPlayer", "targetOpponent" })
                if (n == "damage" || t == "targetPlayer" || t == "targetOpponent") l.Add((n, t, t));
            foreach (var f in new[] { "you", "eachOpponent", "eachPlayer" }) l.Add((n, f, "none"));
        }
        foreach (var f in new[] { "you", "eachOpponent", "eachPlayer" }) l.Add(("createToken", f, "none"));
        return l.OrderBy(x => x.Item1, StringComparer.Ordinal).ThenBy(x => x.Item2, StringComparer.Ordinal)
            .ThenBy(x => x.Item3, StringComparer.Ordinal).ToArray();
    }
    // DERIVED (0.2.19), deprecated for the compiler: the union of target operands that appear in
    // spellTriples and activatedShapes (triggers use you/eachOpponent/eachPlayer, already in the union).
    // spellTriples is authoritative; "targetPermanent" is not a loader-accepted effect target and is gone.
    public static readonly string[] EffectTargets = SpellTriples.Select(t => t.Target)
        .Concat(ActivatedShapes.Select(a => a.Target)).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
    public static readonly string[] SpellTargets = { "none", "targetCreature", "targetSpell", "targetAny", "targetPlayer", "targetOpponent", "targetArtifactOrCreatureYouControl", "targetPermanent", "targetArtifact", "targetEnchantment", "targetCreatureYouControl", "targetArtifactOrCreature" , StackCopies.SpellOrAbility, StackCopies.WithTargets, TargetCardInGraveyard, TargetArtifactOrEnchantment, TargetCreatureYouDontControl, TargetArtifactEnchantmentOrTappedCreature }; // 0.3.51: targetArtifactOrCreature (v0.35, Loran's Escape) // 0.3.47: targetPermanent/Artifact/Enchantment (v0.31); 0.3.49: targetCreatureYouControl (v0.33, a blink)
    /// <summary>G1 (0.3.14): the two new spell words (v06 shorthands; the selectors are in V06Tables).</summary>
    public const string EachCreatureOpponentsControl = "eachCreatureOpponentsControl", TargetArtifactOrCreatureYouControl = "targetArtifactOrCreatureYouControl";
    /// <summary>0.3.35: spell effect nodes that exist only in v0.6+ files (v06.effects[node].since 0.7).</summary>
    internal static readonly HashSet<string> V06OnlySpellNodes = new(StringComparer.Ordinal) { "grantKeyword", "pump" };
    internal static readonly HashSet<string> G1SpellWords = new(StringComparer.Ordinal) { EachCreatureOpponentsControl, TargetArtifactOrCreatureYouControl };
    // Hook slice: instead-nodes implemented in replacement position (skip /
    // moveZone / preventDamage + draw / gainLife same-kind + cross-kind
    // draw→token, damage→draw, damage→gainLife (flat), damage→token).
    // preventDamage/skip stay "not implemented" in one-shot spell and trigger
    // positions (they are instead-only nodes, never cast effects).
    // C1 (schema 0.11): the three entry modifications (enterTapped / enterUntapped / enterWithCounters) on entersBattlefield.
    public static readonly string[] InsteadNodes = { "skip", "moveZone", "preventDamage", "draw", "gainLife", "createToken", "enterTapped", "enterUntapped", "enterWithCounters", "enterAsCopy", "choose", "addDamage", "lifeFloor", Riot.Node };
    public static readonly string[] DefinedInsteadNodes = { "skip", "moveZone", "preventDamage", "draw", "gainLife", "createToken", "enterTapped", "enterUntapped", "enterWithCounters", "enterAsCopy", "choose", "addDamage", "lifeFloor", Riot.Node }; // 0.3.42: redirectDamage is an engine entry (Opal-Eye resolution), not a card node
    /// <summary>0.3.42 (v0.28, D76): damage instead nodes new in card batch 4. addDamage (Torbran, 614.1a) and lifeFloor (Worship,
    /// 120.4c: the result stage) load from a v0.28 file only; redirectDamage (Opal-Eye, 609.7a) is made at resolution only and never
    /// loads from a replacement ability. Manifest `insteadNodesSince`.</summary>
    public static readonly Dictionary<string, string> InsteadNodesSince = new(StringComparer.Ordinal) { ["addDamage"] = Batch4Since, ["lifeFloor"] = Batch4Since };
    /// <summary>0.3.42 (v0.28): a damage replacement's `replaces.source` selector (the damage source, read through the view, I21) takes
    /// these fields; its `while` takes `controls` with a `selector` (the shared condition evaluator).</summary>
    public static readonly string[] DamageSourceFields = { "of", "colors", "anyColors", "types", "controller" };
    public static readonly string[] ReplacementWhileSelectorFields = { "of", "types", "subtypes", "anySubtypes", "supertypes" };
    // replaces.events the hook routes (the six schema events, plus C1's entersBattlefield in 0.11).
    public static readonly string[] ReplacesEvents = { "draw", "damage", "dies", "zoneChange", "lifeGain", "lifeLoss", "entersBattlefield" };

    /// <summary>C1 (ruling 5a5c02b, schema 0.11): entersBattlefield replacements, self scope only (614.1c/614.1d, 614.12). The
    /// loader reads these tables and nothing else; manifest key `entryReplacements` is them serialized (I12). Everything here is
    /// new in Since: a file declaring an earlier schema that uses any of it is rejected by name (I13).</summary>
    public const string EntryReplacementSince = "0.11";
    public const string EntryEvent = "entersBattlefield";
    public static readonly string[] EntryNodes = { "enterTapped", "enterUntapped", "enterWithCounters", "enterAsCopy", "choose", Riot.Node }; // 0.3.38: enterAsCopy, choose (v0.27); D106: riot
    public static readonly string[] EntryBatch3Nodes = { "enterAsCopy", "choose" };
    public static readonly string[] EntryScopes = { "self", "other" };           // 0.3.38 (v0.27): other (with replaces.affected; enterTapped only)
    public static readonly string[] EntryChooseKinds = { "creatureType", "color" }; // 0.3.38 (v0.27, 614.1c): "as this enters, choose ..."
    public static readonly string[] EntryOptionalCostDefined = { "reveal", "payLife" }; // 0.3.38 (v0.27): payLife defined, not implemented
    public static readonly string[] EntryOptionalCostKinds = { "reveal" };
    public static readonly string[] EntryRevealCardFields = { "types", "subtypes", "anySubtypes", "supertypes" };        // position revealCard
    public static readonly string[] EntryAffectedFields = { "of", "types", "notTypes", "subtypes", "controller", "token" }; // position entryAffected
    public static readonly string[] EntryCopySourceFields = { "of", "types", "subtypes", "supertypes", "controller", "other" }; // position copySource
    public static readonly string[] ChooseColors = { "W", "U", "B", "R", "G" };
    public static readonly string[] EntryDurations = { "indefinite" };           // a self entry exists only as its object enters
    public static readonly string[] EntryCounterKinds = { "p1p1" };              // enterWithCounters.kind
    public static readonly string[] EntryAmountKinds = { "fixed" };              // enterWithCounters.amount: an integer >= 1
    /// <summary>D103 (Banner of Kinship): from v0.45 also a named kind (NamedCounters), and {kind: count, of: $yourPermanents}, counted before the move.</summary>
    public const string EntryCountedSince = Batch13Since;
    public static readonly string[] EntryUnlessConditions = { "controls", "any", "not", "opponents" }; // `unless` (INT-6); 0.3.38: opponents (§2.2)
    public static readonly string[] EntryUnlessSelectorOf = { "permanent" };
    public static readonly string[] EntryUnlessSelectorFields = { "of", "types", "notTypes", "subtypes", "notSubtypes", "supertypes", "other" };
    internal static readonly HashSet<string> EntryNodeSet = new(EntryNodes, StringComparer.Ordinal);
    // Damage kind qualifier (0.2.15, schema 0.4): which damage a damage
    // replacement covers. "all" (absent in files) keeps the old behavior;
    // "combat" is the Tangle / Moment's-Peace shape. Loader-rejected on
    // non-damage events; the engine gates in ScopeDamage.
    public static readonly string[] DamageScopes = { "all", "combat" };
    // Fixed (choiceless) preventDamage instead-targets. target* words imply a
    // chosen target, which replacements never select — those load unsupported.
    public static readonly string[] InsteadTargets = { "you", "self", "eachCreature", "eachOpponent", "eachPlayer" };
    public static readonly string[] DefinedInsteadTargets =
        { "you", "targetPlayer", "targetOpponent", "eachOpponent", "eachPlayer", "self", "targetCreature", "targetPermanent", "eachCreature", "targetAny" };

    /// <summary>One implemented (instead node, replaces event) pairing and the
    /// op-modes it accepts (`instead.mode`; absent = flat). The loader's pairing
    /// and mode checks read this table; anything not listed is a named
    /// rejection. Manifest key `insteadPairings` (node → event → modes).</summary>
    public sealed record InsteadPairing(string Node, string Event, string[] Modes);
    private static readonly string[] NoModes = Array.Empty<string>();
    public static readonly InsteadPairing[] InsteadPairings =
    {
        new("skip", "draw", NoModes), new("skip", "damage", NoModes), new("skip", "dies", NoModes),
        new("skip", "zoneChange", NoModes), new("skip", "lifeGain", NoModes), new("skip", "lifeLoss", NoModes),
        new("moveZone", "dies", NoModes), new("moveZone", "zoneChange", NoModes),
        new("preventDamage", "damage", NoModes),
        new("draw", "draw", NoModes), new("draw", "damage", NoModes),
        new("gainLife", "lifeGain", new[] { "double" }), new("gainLife", "damage", NoModes),
        new("createToken", "draw", NoModes), new("createToken", "damage", NoModes),
        new("enterTapped", "entersBattlefield", NoModes), new("enterUntapped", "entersBattlefield", NoModes),
        new("enterWithCounters", "entersBattlefield", NoModes),
        new("enterAsCopy", "entersBattlefield", NoModes), new("choose", "entersBattlefield", NoModes), // 0.3.38 (v0.27)
        new(Riot.Node, "entersBattlefield", NoModes), // D106 (702.136a)
        new("addDamage", "damage", NoModes), new("lifeFloor", "damage", NoModes), // 0.3.42 (v0.28, D76)
    };
    internal static bool Pairs(string node, string ev)
        => InsteadPairings.Any(p => p.Node == node && p.Event == ev);
    internal static string[] ModesFor(string node, string ev)
        => InsteadPairings.FirstOrDefault(p => p.Node == node && p.Event == ev)?.Modes ?? NoModes;
    /// <summary>Absent mode is always allowed (flat); a present one must be listed.</summary>
    internal static bool ModeAllowed(string node, string ev, string? mode)
        => mode == null || ModesFor(node, ev).Contains(mode, StringComparer.Ordinal);

    /// <summary>copySpell `newTargets` values the loader runs (absent = same).
    /// Manifest key `copyNewTargets`.</summary>
    public static readonly string[] CopyNewTargets = { "same", "choose" };

    /// <summary>Card layouts the loader runs (`layout`; absent = normal), and every
    /// layout the schema defines (card-dsl v0.5 `layout` enum). Multi-face layouts
    /// and any `faces` load unsupported. Matched case-insensitively.</summary>
    public static readonly string[] Layouts = { "normal", "adventure", "dfc", Prepared.Layout }; // F: adventure implemented from schema 0.13 (AdventureMinor); 0.3.38: dfc from 0.27 (DfcMinor)
    /// <summary>0.3.38 (v0.27, §4, D73; 712): a transforming double-faced card: `layout: "dfc"` with `faces: [front, back]`, each
    /// face card-shaped; the top level holds only these keys.</summary>
    public const string DfcLayout = "dfc";
    public const int DfcMinor = 27;
    public static readonly string[] DfcCardFields = { "colorIdentity", "faces", "id", "layout", "name", "oracleId" };
    /// <summary>F (0.3.13, CR 716): the adventurer layout and card field, and the schema MINOR that has them.</summary>
    public const string AdventureLayout = "adventure";
    public const int AdventureMinor = 13;
    public static readonly string[] AdventureFields = { "manaCost", "name", "spell", "subtypes", "text", "types" };

    /// <summary>Fields whose value, when present, must be a JSON string (null =
    /// absent). Every enum-valued field of the card-dsl v0.5 schema, plus the
    /// string fields the loader checks against a closed set although the schema
    /// leaves them open (fromZone, toZone, keyword). Read anywhere in a card.</summary>
    public static readonly string[] EnumStringFields =
    {
        "color", "condition", "cost", "damageScope", "delayUntil", "destination", "duration", "event", "kind",
        "layout", "mode", "newTargets", "node", "on", "player", "scope", "static", "target", "targets",
        "fromZone", "toZone", "keyword",
    };
    /// <summary>Fields whose value, when present, must be an array of strings:
    /// colorIdentity (schema enum items) plus the loader's closed-set lists.</summary>
    public static readonly string[] EnumStringArrayFields =
        { "colorIdentity", "types", "supertypes", "keywords", "colors", "addTypes", "removeTypes" };
    internal static readonly HashSet<string> EnumStringFieldSet = new(EnumStringFields, StringComparer.Ordinal);
    internal static readonly HashSet<string> EnumStringArrayFieldSet = new(EnumStringArrayFields, StringComparer.Ordinal);
    public static readonly string[] DefinedLayouts = { "normal", "split", "dfc", "adventure", "mdfc", Prepared.Layout };

    /// <summary>Canonical keywords, read off the engine's Keywords constants (the
    /// same strings EffectHooks.HasKeyword matches), so a new keyword constant
    /// appears in capabilities and loader acceptance together.</summary>
    public static readonly string[] Keywords = typeof(Keywords).GetFields(
        BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && !f.IsInitOnly && f.FieldType == typeof(string))
        .Select(f => (string)f.GetRawConstantValue()!)
        .OrderBy(k => k, StringComparer.Ordinal).ToArray();

    /// <summary>D97: the keywords an effect may give or a selector may name: all but convoke and improvise, which only a card's own spell has here,
    /// and changeling and riot, which only a card itself has (D106: Rhythm of the Wild's riot is an entry replacement). An effect that gives them is refused by name.</summary>
    public static readonly string[] OwnKeywords = { MtgEngine.Keywords.Changeling, MtgEngine.Keywords.Convoke, MtgEngine.Keywords.Improvise, MtgEngine.Keywords.Riot };
    public static readonly string[] GrantableKeywords = Keywords.Except(OwnKeywords).ToArray();

    internal static readonly HashSet<(string, string, string)> SpellTripleSet = new(SpellTriples);
    internal static readonly HashSet<string> SpellEffectNodeSet = new(SpellEffectNodes, StringComparer.Ordinal);
    internal static readonly HashSet<string> TriggerEffectNodeSet = new(TriggerEffectNodes, StringComparer.Ordinal);
    internal static readonly HashSet<string> ActivatedEffectNodeSet = new(ActivatedEffectNodes, StringComparer.Ordinal);
    internal static readonly HashSet<string> DefinedEffectNodeSet = new(DefinedEffectNodes, StringComparer.Ordinal);
    internal static readonly HashSet<string> SelfScopedTriggerEventSet = new(SelfScopedTriggerEvents, StringComparer.Ordinal);
    internal static readonly HashSet<string> TriggerScopeSet = new(TriggerScopes, StringComparer.Ordinal);
    internal static readonly HashSet<string> CostSet = new(Costs, StringComparer.Ordinal);
    internal static readonly HashSet<string> ConditionSet = new(Conditions, StringComparer.Ordinal);
    internal static readonly HashSet<string> DelayStepSet = new(DelaySteps, StringComparer.Ordinal);
    internal static readonly HashSet<string> DefinedDelayStepSet = new(DefinedDelaySteps, StringComparer.Ordinal);
    internal static readonly HashSet<string> DurationSet = new(Durations, StringComparer.Ordinal);
    internal static readonly HashSet<string> DefinedDurationSet = new(DefinedDurations, StringComparer.Ordinal);
    internal static readonly HashSet<string> StaticEffectSet = new(StaticEffects, StringComparer.Ordinal);
    internal static readonly HashSet<string> DefinedStaticEffectSet = new(DefinedStaticEffects, StringComparer.Ordinal);
    internal static readonly HashSet<string> StaticTargetSet = new(StaticTargets, StringComparer.Ordinal);
    internal static readonly HashSet<string> SpellTargetSet = new(SpellTargets, StringComparer.Ordinal);
    internal static readonly HashSet<string> InsteadNodeSet = new(InsteadNodes, StringComparer.Ordinal);
    internal static readonly HashSet<string> DefinedInsteadNodeSet = new(DefinedInsteadNodes, StringComparer.Ordinal);
    internal static readonly HashSet<string> ReplacesEventSet = new(ReplacesEvents, StringComparer.Ordinal);
    internal static readonly HashSet<string> DamageScopeSet = new(DamageScopes, StringComparer.Ordinal);
    internal static readonly HashSet<string> InsteadTargetSet = new(InsteadTargets, StringComparer.Ordinal);
    internal static readonly HashSet<string> DefinedInsteadTargetSet = new(DefinedInsteadTargets, StringComparer.Ordinal);
    internal static readonly HashSet<string> KeywordSet = new(Keywords, StringComparer.OrdinalIgnoreCase);
    internal static readonly HashSet<string> LayoutSet = new(Layouts, StringComparer.OrdinalIgnoreCase);
    internal static readonly HashSet<string> CopyNewTargetSet = new(CopyNewTargets, StringComparer.Ordinal);
}

/// <summary>Compiler-facing manifest, generated from DslVocabulary (the loader's
/// own dispatch tables). Every list here is the interpreter's list.</summary>
public static class DslCapabilities
{
    public static readonly string[] EffectNodesImplemented = DslVocabulary.SpellEffectNodes
        .Concat(DslVocabulary.TriggerEffectNodes).Concat(DslVocabulary.ActivatedEffectNodes)
        .Distinct().OrderBy(s => s, StringComparer.Ordinal).ToArray();
    public static readonly string[] EffectNodesDefinedNotImplemented = DslVocabulary.DefinedEffectNodes
        .Where(n => !DslVocabulary.SpellEffectNodeSet.Contains(n)
            && !DslVocabulary.TriggerEffectNodeSet.Contains(n)
            && !DslVocabulary.ActivatedEffectNodeSet.Contains(n))
        .OrderBy(s => s, StringComparer.Ordinal).ToArray();
    public static readonly string[] TriggerEvents =
        DslVocabulary.TriggerEventsByName.Keys.OrderBy(s => s, StringComparer.Ordinal).ToArray();
    public static readonly string[] Keywords = DslVocabulary.Keywords;
    public static readonly string[] Costs = DslVocabulary.Costs;
    public static readonly string[] Conditions = DslVocabulary.Conditions;
    public static readonly string[] Steps = DslVocabulary.DelaySteps;
    public static readonly string[] StepsDefinedNotImplemented = DslVocabulary.DefinedDelaySteps
        .Where(s => !DslVocabulary.DelayStepSet.Contains(s))
        .OrderBy(s => s, StringComparer.Ordinal).ToArray();
    public static readonly string[] Durations = DslVocabulary.Durations;
    public static readonly string[] DurationsDefinedNotImplemented = DslVocabulary.DefinedDurations
        .Where(s => !DslVocabulary.DurationSet.Contains(s))
        .OrderBy(s => s, StringComparer.Ordinal).ToArray();
    public static readonly string[] StaticEffects = DslVocabulary.StaticEffects;
    public static readonly string[] StaticEffectsDefinedNotImplemented = DslVocabulary.DefinedStaticEffects
        .Where(s => !DslVocabulary.StaticEffectSet.Contains(s))
        .OrderBy(s => s, StringComparer.Ordinal).ToArray();
    public static readonly string[] StaticTargets = DslVocabulary.StaticTargets;
    public static readonly string[] TriggerScopes = DslVocabulary.TriggerScopes;
    public static readonly string[] InsteadNodes = DslVocabulary.InsteadNodes;
    public static readonly string[] InsteadNodesDefinedNotImplemented = DslVocabulary.DefinedInsteadNodes
        .Where(s => !DslVocabulary.InsteadNodeSet.Contains(s))
        .OrderBy(s => s, StringComparer.Ordinal).ToArray();
    public static readonly string[] ReplacesEvents = DslVocabulary.ReplacesEvents;
    public static readonly string[] DamageScopes = DslVocabulary.DamageScopes;
    public static readonly string[] EffectTargets = DslVocabulary.EffectTargets;
    public static readonly string[] SpellTargets = DslVocabulary.SpellTargets;
    public static readonly string[] SelfScopedTriggerEvents = DslVocabulary.SelfScopedTriggerEvents;
    public static readonly Dictionary<string, int> EffectsPerAbility = DslVocabulary.EffectsPerAbility.ToDictionary(e => e.Kind, e => e.Count);
    public static readonly object[] ActivatedShapes = DslVocabulary.ActivatedShapes
        .Select(a => (object)new Dictionary<string, string> { ["cost"] = a.Cost, ["node"] = a.Node, ["target"] = a.Target }).ToArray();
    public static readonly Dictionary<string, object> Ward = new()
    { ["costKinds"] = DslVocabulary.WardCostKinds, ["maxPerCard"] = DslVocabulary.WardMaxPerCard };
    public static readonly string[] UnsupportedCardKeys = DslVocabulary.UnsupportedCardKeys;
    /// <summary>0.3.21 (walkthrough 2026-11-28 §5): cost modifiers as implemented in part 1, from the DslVocabulary tables the loader reads.</summary>
    public static readonly Dictionary<string, object> CostModifiers = new()
    {
        ["since"] = "0.16",
        ["positions"] = DslVocabulary.CostModifierPositions,
        ["appliesTo"] = DslVocabulary.CostModifierAppliesTo,
        ["directions"] = DslVocabulary.CostModifierDirections,
        ["amountKinds"] = DslVocabulary.CostModifierAmountKinds,
        ["affected"] = DslVocabulary.CostModifierAffectedFields,
        ["turn"] = DslVocabulary.CostModifierTurns,
        ["reductionGenericOnly"] = DslVocabulary.CostReductionGenericOnly,
        ["order"] = "increasesThenReductions", // INT-14 (601.2f), floor {0} per component (118.7a)
    };
    public static readonly object[] SpellTriples = DslVocabulary.SpellTriples
        .Select(t => (object)new Dictionary<string, string> { ["node"] = t.Node, ["target"] = t.Target, ["targets"] = t.Targets }).ToArray();
    public static readonly string[] CardTypes = DslVocabulary.CardTypeNames.OrderBy(s => s, StringComparer.Ordinal).ToArray();
    public static readonly string[] Supertypes = DslVocabulary.Supertypes;
    /// <summary>node → event → modes, in InsteadNodes / ReplacesEvents order.</summary>
    public static readonly Dictionary<string, Dictionary<string, string[]>> InsteadPairings =
        DslVocabulary.InsteadNodes
            .Where(n => DslVocabulary.InsteadPairings.Any(p => p.Node == n))
            .ToDictionary(n => n, n => DslVocabulary.ReplacesEvents
                .Where(e => DslVocabulary.Pairs(n, e))
                .ToDictionary(e => e, e => DslVocabulary.ModesFor(n, e)));
    public static readonly string[] InsteadTargets = DslVocabulary.InsteadTargets;
    public static readonly string[] CopyNewTargets = DslVocabulary.CopyNewTargets;
    /// <summary>C1: the entersBattlefield replacement tables (schema 0.11+ only; see DslVocabulary.EntryReplacementSince).</summary>
    public static readonly Dictionary<string, object> EntryReplacements = new()
    {
        ["since"] = DslVocabulary.EntryReplacementSince,
        ["event"] = DslVocabulary.EntryEvent,
        ["scopes"] = DslVocabulary.EntryScopes,
        ["nodes"] = DslVocabulary.EntryNodes,
        ["durations"] = DslVocabulary.EntryDurations,
        ["counterKinds"] = DslVocabulary.EntryCounterKinds,
        ["amountKinds"] = DslVocabulary.EntryAmountKinds,
        ["counted"] = new Dictionary<string, object> { ["since"] = DslVocabulary.EntryCountedSince, ["node"] = "enterWithCounters", ["namedCounters"] = true, ["amountKind"] = "count", ["of"] = "$yourPermanents" }, // D103
        ["unless"] = new Dictionary<string, object>
        {
            ["conditions"] = DslVocabulary.EntryUnlessConditions,
            ["selectorOf"] = DslVocabulary.EntryUnlessSelectorOf,
            ["selectorFields"] = DslVocabulary.EntryUnlessSelectorFields,
            ["evaluatedOn"] = "stateBeforeTheMove", // INT-6
        },
        // 0.3.38 (v0.27, D71): what batch 3 added, each from its MINOR (Unimplemented before it): the nodes, the `other` scope
        // (with replaces.affected, enterTapped only), the unless condition `opponents`, and the optional cost (reveal a card from hand).
        ["nodesSince"] = DslVocabulary.EntryBatch3Nodes.ToDictionary(n => n, _ => DslVocabulary.Batch3Since).Append(new(Riot.Node, Riot.Since)).ToDictionary(k => k.Key, k => k.Value),
        ["scopesSince"] = new Dictionary<string, string> { ["other"] = DslVocabulary.Batch3Since },
        ["otherScopeNodes"] = new[] { "enterTapped", Riot.Node }, ["otherScopeOnlyNodes"] = new[] { Riot.Node }, // D106: a card's own riot is the keyword
        ["affectedFields"] = DslVocabulary.EntryAffectedFields,
        ["copySourceFields"] = DslVocabulary.EntryCopySourceFields,
        ["chooseKinds"] = DslVocabulary.EntryChooseKinds,
        ["chooseWord"] = ChosenWords.Manifest, // D99
        ["unlessConditionsSince"] = new Dictionary<string, string> { ["opponents"] = DslVocabulary.Batch3Since },
        ["optionalCost"] = new Dictionary<string, object>
        {
            ["since"] = DslVocabulary.Batch3Since, ["kinds"] = DslVocabulary.EntryOptionalCostKinds, ["defined"] = DslVocabulary.EntryOptionalCostDefined,
            ["from"] = new[] { "hand" }, ["cardFields"] = DslVocabulary.EntryRevealCardFields, ["nodes"] = new[] { "enterTapped", "enterUntapped", "enterWithCounters" },
        },
        ["tokens"] = "applied", // 0.3.38 (D41 amended, D71): a token applies its own self entries (printed, or copied: 707.5, O-16 closed) and other-scope entries (614.1d); entry choices are not asked for a token (O-47)
    };
    /// <summary>0.3.31 (v0.24, ruling 767b7d2): preventDamage amount words, the replacement gate's conditions, and how long a
    /// prevention lasts by where it came from: a static ability's applies to each event separately (615.10), a resolved spell's
    /// is a shield counted down to 0 (615.7); "all" is never counted.</summary>
    public static readonly Dictionary<string, object> Prevention = new()
    {
        ["since"] = DslVocabulary.PreventionSince,
        ["amountWords"] = DslVocabulary.PreventAmountWords,
        ["gateConditions"] = DslVocabulary.ReplacementGateConditions,
        ["turnWhose"] = DslVocabulary.TurnWhose,
        ["turnGateEvents"] = DslVocabulary.TurnGateEvents,
        ["static"] = "eachEvent",
        ["resolved"] = "shield",
    };
    public static readonly string[] Layouts = DslVocabulary.Layouts;
    public static readonly string[] LayoutsDefinedNotImplemented = DslVocabulary.DefinedLayouts
        .Where(s => !DslVocabulary.LayoutSet.Contains(s))
        .OrderBy(s => s, StringComparer.Ordinal).ToArray();

    public static string ToJson()
    {
        var doc = new Dictionary<string, object>
        {
            ["engine"] = EngineVersion.Current,
            ["dsl"] = DslVersion.Supported,
            ["dslAccepted"] = DslVersion.Accepted,
            ["comprehensiveRules"] = RulesVersion.EffectiveDate,
            ["effectNodes"] = EffectNodesImplemented,
            ["effectNodesDefinedNotImplemented"] = EffectNodesDefinedNotImplemented,
            ["triggerEvents"] = TriggerEvents,
            ["keywords"] = Keywords,
            ["ownKeywords"] = DslVocabulary.OwnKeywords, // D106: only a card itself has these; no effect gives them
            ["keywordsSince"] = DslVocabulary.KeywordsSince.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => k.Value), // 0.3.37
            ["costs"] = Costs,
            ["conditions"] = Conditions,
            ["steps"] = Steps,
            ["stepsDefinedNotImplemented"] = StepsDefinedNotImplemented,
            ["durations"] = Durations,
            ["durationsDefinedNotImplemented"] = DurationsDefinedNotImplemented,
            ["staticEffects"] = StaticEffects,
            ["staticEffectsDefinedNotImplemented"] = StaticEffectsDefinedNotImplemented,
            ["staticTargets"] = StaticTargets,
            ["insteadNodes"] = InsteadNodes,
            ["insteadNodesDefinedNotImplemented"] = InsteadNodesDefinedNotImplemented,
            ["replacesEvents"] = ReplacesEvents,
            ["damageScopes"] = DamageScopes,
            ["insteadPairings"] = InsteadPairings,
            ["insteadTargets"] = InsteadTargets,
            ["copyNewTargets"] = CopyNewTargets,
            ["replacementOrdering"] = "interactive-616.1", // 616.1: affected player orders simultaneous replacements
            ["entryReplacements"] = EntryReplacements,
            ["prevention"] = Prevention,
            ["delayedTriggers"] = new Dictionary<string, object> { ["effectsNotImplemented"] = DslVocabulary.DelayedEffectsNotImplemented, ["flagsNotImplemented"] = DslVocabulary.DelayedFlagsNotImplemented },
            ["triggerScopes"] = TriggerScopes,
            ["effectTargets"] = EffectTargets,
            ["spellTargets"] = SpellTargets,
            ["spellTriples"] = SpellTriples,
            ["selfScopedTriggerEvents"] = SelfScopedTriggerEvents,
            ["effectsPerAbility"] = EffectsPerAbility,
            ["activatedShapes"] = ActivatedShapes,
            ["ward"] = Ward,
            ["costModifiers"] = CostModifiers,
            ["unsupportedCardKeys"] = UnsupportedCardKeys,
            ["cardTypes"] = CardTypes,
            ["supertypes"] = Supertypes,
            ["layouts"] = Layouts,
            ["layoutsDefinedNotImplemented"] = LayoutsDefinedNotImplemented,
            ["rejectionCauses"] = RejectionCauses.All,
            ["triggerShapes"] = DslVocabulary.TriggerShapes.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => k.Value),
            ["v06"] = JsonSerializer.SerializeToElement(V06Tables.Default.ToManifest(), V06Tables.ManifestJson),
        };
        return JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true });
    }
}

/// <summary>DSL-driven card loader. Replaces the ad-hoc cards.json format.</summary>
public static partial class DslLoader
{
    /// <summary>TEST-ONLY ablation (ruling 04ed6c9 item 4): load a card whose replacement abilities reach the reserved index 62
    /// (903.9b's), as before part B, when the id silently collided. Never set by engine code.</summary>
    internal static bool TestAllowReservedReplacementIndex { get; set; }
    /// <summary>0.3.31 TEST-ONLY ablation (ruling 767b7d2): load `delayUntil` with `optional` / with `search` as before (the flag or spec
    /// silently dropped at fire). Never set by engine code; StaticGuard resets it.</summary>
    [Flags] internal enum DelayedAblation { None = 0, AcceptOptional = 1, AcceptSearch = 2 }
    internal static DelayedAblation TestDelayedAblation { get; set; }
    public static CardDatabase LoadFromJson(string json)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (Exception ex) { throw new InvalidDataException($"Card file is not valid JSON: {ex.Message}"); }
        using (doc)
        {
            var root = doc.RootElement;
            JsonElement cardsEl;
            string fileVersion = "";
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("cards", out var c)
                && c.ValueKind == JsonValueKind.Array)
            {
                cardsEl = c;
                string ver = root.TryGetProperty("schemaVersion", out var v) && v.ValueKind == JsonValueKind.String
                    ? v.GetString() ?? "" : "";
                if (!DslVersion.IsCompatible(ver, out string reason))
                    throw new InvalidDataException($"Card file rejected: {reason}.");
                fileVersion = ver;
            }
            else if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("id", out _))
            {
                // Single-card file (check-card): must still carry its schemaVersion.
                string ver = root.TryGetProperty("schemaVersion", out var v) && v.ValueKind == JsonValueKind.String
                    ? v.GetString() ?? "" : "";
                if (!DslVersion.IsCompatible(ver, out string reason))
                    throw new InvalidDataException($"Card file rejected: {reason}.");
                // 0.3.3: the file's schemaVersion is not a card field; the card is read without it.
                var bare = System.Text.Json.Nodes.JsonNode.Parse(root.GetRawText())!.AsObject();
                bare.Remove("schemaVersion");
                using var bareDoc = JsonDocument.Parse(bare.ToJsonString());
                return LoadCards(new[] { bareDoc.RootElement.Clone() }, ver);
            }
            else throw new InvalidDataException("Card file must be a DSL doc {schemaVersion, cards[]} or a single card object with schemaVersion.");
            var list = new List<JsonElement>();
            foreach (var e in cardsEl.EnumerateArray()) list.Add(e);
            return LoadCards(list, fileVersion);
        }
    }

    /// <summary>True when the file's MAJOR.MINOR is 0.6 (PATCH ignored): its cards go through the v0.6 checker.</summary>
    private static bool IsV06(string version) => V06Minor(version) >= 6;
    /// <summary>The file's MINOR (0.6 and 0.7 files share the v0.6 checker; 0.7 adds vocabulary marked Since "0.7").</summary>
    private static int V06Minor(string version)
    {
        var p = version.Trim().Split('.');
        return p.Length >= 2 && p[0] == "0" && int.TryParse(p[1], out int m) ? m : -1;
    }

    /// <summary>Test-only seam (0.3.3, ruling 9be8fc7 F1b): sees each loaded file's version, raw card texts and their
    /// definitions (same order), so the runner can export the cards it accepted for the schema-conformance CI step.
    /// Only tests may set it (pinned by I1's IL scan).</summary>
    internal static Action<string, IReadOnlyList<string>, IReadOnlyList<CardDefinition>>? TestLoadHook { get; set; }

    private static CardDatabase LoadCards(IList<JsonElement> cards, string version)
    {
        var defs = new List<CardDefinition>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Loader-registered token defs (createToken) land in the same database
        // under deterministic ids, so the engine resolves them like any card.
        var extra = new List<CardDefinition>();
        bool v06 = IsV06(version);
        int minor = V06Minor(version);
        foreach (var c in cards) defs.Add(v06 ? ParseCardV06(c, seen, extra, minor) : ParseCardLowered(c, seen, extra, minor)); // 0.3.0: pre-0.6 cards are lowered
        TestLoadHook?.Invoke(version, cards.Select(c => c.GetRawText()).ToList(), defs);
        defs.AddRange(extra);
        return new CardDatabase(defs);
    }

    private static string Req(JsonElement c, string prop, string card)
    {
        if (!c.TryGetProperty(prop, out var v) || v.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(v.GetString()))
            throw new InvalidDataException($"Card '{card}': missing required string '{prop}'.");
        return v.GetString()!;
    }

    /// <param name="v06Words">AE: the card is a reduced v0.6+ card, so the v0.6-only words (V06Tables.V06OnlyShorthands) and the
    /// attach node are accepted. False for the pre-0.6 parse (the lowering cross-check), which keeps rejecting them.</param>
    /// <param name="dslMinor">C1: the file's schema MINOR (gates vocabulary marked Since a later minor in the passthrough
    /// replacement body, I13). -1 = unknown: everything newer than 0.10 is rejected.</param>
    private static readonly string[] PrintedColorLetters = { "W", "U", "B", "R", "G" };

    private static CardDefinition ParseCard(JsonElement c, HashSet<string> seen, List<CardDefinition> extra,
        string? forcedBad = null, string? forcedCause = null, bool v06Words = false, int dslMinor = -1, bool asMode = false)
    {
        string? graveyardTarget = null; // the selector of a spell's "target card from a graveyard"
        string id = Req(c, "id", "?");
        if (!seen.Add(id)) throw new InvalidDataException($"Duplicate card id '{id}'.");
        string oracleId = Req(c, "oracleId", id);
        string name = Req(c, "name", id);
        if (!c.TryGetProperty("types", out var typesEl) || typesEl.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException($"Card '{id}': missing required 'types' array.");
        var types = typesEl.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String)
            .Select(e => e.GetString()!.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); // 0.3.33: a set (D65)
        // I9 (0.2.18): an enum-valued field holding a non-string never loads
        // silently and never crashes a later GetString(). Checked first, so it
        // is the card's reason and nothing below reads the bad value.
        // 0.3.0: a v0.6 card the checker rejected arrives with its reason and cause (the abilities are then not parsed).
        string? bad = forcedBad ?? NonStringEnumField(c); // first unsupported reason wins; card still loads
        // 0.3.33 (ruling 5d9d7e3): the printed type list is the card's only type data (CardKind removed, D65).
        foreach (var t in types)
            if (!Planeswalkers.IsCardType(t, dslMinor, StringComparer.OrdinalIgnoreCase)) bad ??= $"card type '{t}' not implemented";
        if (types.Count == 0) bad ??= "types must not be empty";
        bad ??= DslVocabulary.TypeSetProblem(types, StringComparer.OrdinalIgnoreCase, out _);
        if (dslMinor >= DslVocabulary.MinorOf(Planeswalkers.Since)) bad ??= Planeswalkers.Refusal(c); // D107
        bool isPlaneswalker = types.Contains(Planeswalkers.Type, StringComparer.OrdinalIgnoreCase);
        bool isCreature = types.Contains("Creature", StringComparer.OrdinalIgnoreCase);
        bool isSpellCard = types.Any(t => DslVocabulary.AloneCardTypes.Contains(t, StringComparer.OrdinalIgnoreCase));

        var supertypes = StrList(c, "supertypes");
        bool legendary = false, basic = false;
        foreach (var s in supertypes)
        {
            if (!DslVocabulary.Supertypes.Contains(s, StringComparer.OrdinalIgnoreCase))
                bad ??= $"supertype '{s}' not implemented in Phase 2";
            else if (s.Equals("Legendary", StringComparison.OrdinalIgnoreCase)) legendary = true;
            else basic = true;
        }
        var subtypes = StrList(c, "subtypes").Select(SubtypeTable.Normalize).ToList(); // 0.3.1: CR U+2019 read as U+0027

        ManaCost? cost = null;
        if (c.TryGetProperty("manaCost", out var costEl) && costEl.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(costEl.GetString()))
        {
            try { cost = ManaCost.Parse(costEl.GetString()!, allowX: dslMinor >= DslVocabulary.MinorOf(XAmounts.Since)); } // 107.3 (D96)
            catch (Exception ex) when (bad != null) { _ = ex; cost = null; } // 0.3.21 (W5): already rejected by name (e.g. {X}, 107.3a): loads unsupported
            catch (Exception ex) { throw new InvalidDataException($"Card '{id}': bad manaCost: {ex.Message}"); }
            // 0.3.42 (D77, 107.4f): a Phyrexian symbol in a card's cost is read from schema 0.28 on
            if (cost is { HasPhyrexian: true } && dslMinor < DslVocabulary.Batch4Minor) bad ??= "Phyrexian mana symbol in a mana cost needs schema 0.28 (107.4f)";
        }

        // 0.3.22 (ruling 11dcff7 P1, v0.17): the colour indicator (204), the printed colours when present (else the mana cost, 202.2a).
        List<string>? indicator = null;
        if (c.TryGetProperty("colors", out var colEl) && dslMinor >= 17)
        {
            indicator = StrList(c, "colors");
            if (bad == null && (colEl.ValueKind != JsonValueKind.Array || indicator.Count == 0 || indicator.Any(x => !PrintedColorLetters.Contains(x))))
                bad = "card 'colors' must be a non-empty list of W/U/B/R/G (colour indicator, 204)";
        }

        int? power = IntProp(c, "power"), toughness = IntProp(c, "toughness");
        if (bad == null && isCreature && (power == null || toughness == null))
            throw new InvalidDataException($"Card '{id}': creature needs power and toughness.");

        List<string>? keywords = null;
        if (c.TryGetProperty("keywords", out var kwEl) && kwEl.ValueKind == JsonValueKind.Array)
        {
            keywords = new List<string>();
            foreach (var k in kwEl.EnumerateArray())
            {
                if (k.ValueKind != JsonValueKind.String) continue;
                string kw0 = k.GetString()!.Trim();
                string kw = v06Words && kw0.Contains(':') ? kw0 : kw0.ToLowerInvariant().Replace("-", "_"); // 0.3.36: canonical forms keep their case
                if (!DslVocabulary.IsKeyword(kw, v06Words))
                { bad ??= $"keyword '{kw}' not implemented in Phase 2"; continue; }
                keywords.Add(kw);
            }
        }

        if (bad == null && !v06Words && HasArtifactToken(c)) bad = "createToken types [Artifact] needs a v0.6+ file"; // E8a row 9
        ManaColor? produces = null;
        List<TriggerDef>? trigs = null;
        ManaCost? ward = null;
        int wardCount = 0;
        List<string>? statics = null;
        List<StaticDef>? sdefs = null;
        List<ReplacementDef>? rdefs = null;
        List<ActivatedDef>? acts = null;
        List<GrantedAbility>? granted = null; // 0.3.36: abilities this card's grantAbility statics give
        List<RuleStaticDef>? ruleStatics = null; // 0.3.42 (D77): attackCost and the other rule statics
        List<CostModifierDef>? cmods = null; // 0.3.21
        CostModifierDef? selfCm = null;      // 0.3.21: card field costModifier (W4)
        bool freeCmd = false; // E9a row 4: card field alternativeCost
        if (bad == null && c.TryGetProperty("alternativeCost", out var altEl))
        {
            if (dslMinor < 40) bad = $"card key 'alternativeCost' needs schema {DslVocabulary.Batch9aSince}";
            else if (!E9aLists.IsFreeWithCommander(altEl)) bad = E9aLists.AlternativeCostRefused;
            else freeCmd = true;
        }
        ManaCost? sneak = null; // D114: card field sneak
        if (bad == null && c.TryGetProperty(SneakField.Name, out var snEl))
        {
            if (dslMinor < DslVocabulary.MinorOf(SneakField.Since)) bad = $"card key '{SneakField.Name}' needs schema {SneakField.Since}";
            else if (!SneakField.Fits(c, snEl)) bad = SneakField.Refused;
            else sneak = ManaCost.Parse(snEl.GetString()!);
        }
        if (bad == null && c.TryGetProperty("costModifier", out var scmEl))
        {
            if (dslMinor < 16) bad = "card key 'costModifier' needs a v0.16 file"; // a pre-0.16 or lowered file never reads it
            else if (!TryCostModifier(scmEl, false, out selfCm, out string scwhy)) bad = scwhy;
        }

        if (c.TryGetProperty("abilities", out var abEl) && abEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in abEl.EnumerateArray())
            {
                if (bad != null) break;
                if (a.ValueKind != JsonValueKind.Object) { bad = "ability must be an object"; break; }
                string ak = a.TryGetProperty("kind", out var akEl) && akEl.ValueKind == JsonValueKind.String
                    ? akEl.GetString()! : "";
                switch (ak)
                {
                    case "activated" when IsLegacyLandMana(a, types):
                        if (!TryLandMana(a, out ManaColor col, out string why)) bad = why;
                        else produces = col;
                        break;
                    case "activated":
                        {
                            acts ??= new List<ActivatedDef>();
                            var ad = TryActivated(a, acts.Count, id, oracleId, extra, out string? awhy, v06Words);
                            if (ad == null) bad = awhy; else acts.Add(ClassLevels.Marked(a, LastingGrants.Register(ad, id, ref granted))); // D106, D109
                            break;
                        }
                    case "triggered":
                        trigs ??= new List<TriggerDef>();
                        var td = TryTrigger(a, out string? twhy, v06Words, id, oracleId, extra);
                        if (td == null) bad = twhy;
                        else
                        {
                            if (a.TryGetProperty("expandedFrom", out var tkf) && tkf.ValueKind == JsonValueKind.String) td = td with { KeywordOf = tkf.GetString() }; // 0.3.45
                            if (a.TryGetProperty("limit", out _) && dslMinor >= 40) // E9a row 8
                            {
                                if (!E9aLists.IsLimited(a, dslMinor)) { bad = E9aLists.TriggerLimitRefused; break; }
                                td = td with { OncePerTurn = trigs.Count };
                            }
                            if (a.TryGetProperty(ChosenWords.Field, out var icEl) && icEl.ValueKind == JsonValueKind.String) td = td with { IfChosen = icEl.GetString() }; // D99
                            td = Sagas.Marked(a, ClassLevels.Marked(a, td)); // D109, D118
                            trigs.Add(a.TryGetProperty("effects", out var tes) && tes.ValueKind == JsonValueKind.Array && tes.GetArrayLength() == 1
                                ? td with { Amount = ComputedOfAny(tes[0]) } : td); // 0.3.25 (v0.18)
                        }
                        break;
                    case "static" when a.TryGetProperty("static", out var rsEl) && rsEl.ValueKind == JsonValueKind.String
                                       && DslVocabulary.RuleStaticNodes.Contains(rsEl.GetString()!):
                        if (!TryRuleStatic(a, dslMinor, out var rsd, out string rswhy)) bad = rswhy;
                        else (ruleStatics ??= new List<RuleStaticDef>()).Add(ClassLevels.Marked(a, rsd!));
                        break;
                    case "static":
                        if (!TryStatic(a, out StaticDef? sd, out string swhy, v06Words)) bad = swhy;
                        else
                        {
                            if (sd!.Node == "grantAbility")
                            {
                                // 0.3.36 (113.10, 613.1f): the granted ability is stored on THIS (the source's) definition; the static
                                // entry names it by index, and the object that has it reads it from here (EffectHooks.GrantedAbilitiesOf).
                                var ga = a.GetProperty("ability");
                                string gk = ga.TryGetProperty("kind", out var gkEl) && gkEl.ValueKind == JsonValueKind.String ? gkEl.GetString()! : "";
                                granted ??= new List<GrantedAbility>();
                                if (gk == "activated")
                                {
                                    var gad = TryActivated(ga, 0, id, oracleId, extra, out string? gwhy, v06Words);
                                    if (gad == null) { bad = gwhy; break; }
                                    // 0.3.42 (v0.28, §8, Goldspan): a granted mana ability (605.1a) from v0.28; a hand ability still not.
                                    if ((gad.IsManaAbility && dslMinor < DslVocabulary.Batch4Minor) || gad.Zone != "battlefield") { bad = "a granted mana ability (before v0.28) or hand ability not implemented"; break; }
                                    gad = LastingGrants.Register(gad, id, ref granted); granted!.Add(new GrantedAbility(gad, null)); // D106
                                }
                                else if (gk == "triggered")
                                {
                                    var gtd = TryTrigger(ga, out string? gwhy, v06Words, id, oracleId, extra);
                                    if (gtd == null) { bad = gwhy; break; }
                                    if (ga.TryGetProperty("limit", out _)) { bad = E9aLists.TriggerLimitRefused; break; } // E9a row 8
                                    granted.Add(new GrantedAbility(null, ga.TryGetProperty("effects", out var gtes) && gtes.ValueKind == JsonValueKind.Array && gtes.GetArrayLength() == 1
                                        ? gtd with { Amount = ComputedOfAny(gtes[0]) } : gtd));
                                }
                                else { bad = $"granted ability kind '{gk}' not implemented"; break; }
                                sd = sd with { GrantIndex = granted.Count - 1 };
                            }
                            statics ??= new List<string>(); statics.Add(sd.Node); sdefs ??= new List<StaticDef>(); sdefs.Add(ClassLevels.Marked(a, sd));
                        }
                        break;
                    case "ward":
                        if (!TryWard(a, out ManaCost? wc, out string wwhy)) bad = wwhy;
                        else if (wardCount >= DslVocabulary.WardMaxPerCard) bad = "multiple ward abilities not implemented in Phase 2";
                        else { ward = wc; wardCount++; }
                        break;
                    case "costModifier": // 0.3.21 (v0.16): a static cost modifier (601.2f)
                        if (dslMinor < 16) { bad = "ability kind 'costModifier' needs a v0.16 file"; break; }
                        if (!TryCostModifier(a, true, out var cmd, out string cwhy)) bad = cwhy;
                        else { cmods ??= new List<CostModifierDef>(); cmods.Add(cmd!); }
                        break;
                    case "replacement":
                        if (!TryReplacement(a, id, oracleId, isSpellCard, extra, out ReplacementDef? rd, out string rwhy, dslMinor)) bad = rwhy;
                        else
                        {
                            rdefs ??= new List<ReplacementDef>(); rdefs.Add(rd);
                            // CZ part B (ruling 04ed6c9 item 4): ability index 62 is 903.9b's in the synthesised-entry id encoding.
                            if (rdefs.Count > ReplacementEngine.CommanderReturnIndex && !TestAllowReservedReplacementIndex)
                                bad = $"replacement abilities: at most {ReplacementEngine.CommanderReturnIndex} per card (ability index {ReplacementEngine.CommanderReturnIndex} is reserved for 903.9b, the commander's return)";
                        }
                        break;
                    default: bad = $"ability kind '{ak}' not implemented in Phase 2"; break;
                }
            }
        }

        bad ??= E8bLists.ChosenOnEntryToo(c); // E8b (607.2d)
        bad ??= ChosenWords.Refusal(c); // D99 (607.2m)

        CardEffect effect = CardEffect.None;
        int effectValue = 0, targetsRequired = 0;
        string targetType = "";
        string? effectTargetPlayer = null, tokenId = null, counterKind = null;
        Zone? moveDestination = null;
        bool moveToLibraryTop = false;
        string? copyNewTargets = null;
        List<string>? copyExceptKw = null, copyExceptTy = null;
        int copyPlus = 0;
        List<string>? grantedKeywords = null;
        (int P, int T)? spellPump = null; // 0.3.35: a pump spell's +P/+T
        SearchSpec? search = null; // I: a search spell
        ComputedAmount? effectAmount = null; // 0.3.25 (v0.18): a computed amount
        string? effectGroupSelector = null; // 0.3.38 (v0.27, §5): damage to each [selector]
        ImmutableArray<AbilityEffect>? spellList = null; // 0.3.46 (v0.30, D81): a spell's effect list
        string? describedTarget = null; // D127: what a spell's target must be, whole
        bool anyNumberOfTargets = false; // 0.3.49 (v0.33, D84): "any number of target ..." (601.2c)
        ComputedAmount? upToTargets = null; // D96: "up to X target ..."
        string? spellTargetWord = null; // 0.3.51 (v0.35, E6b): a list spell targeted by its `targets` word alone
        if (c.TryGetProperty("spell", out var spEl) && spEl.ValueKind == JsonValueKind.Object)
        {
            if (bad == null && !isSpellCard && !IsCloneShape(types, spEl))
                bad = "spell body on a non-spell card";
            if (bad == null)
            {
                string tgt = spEl.TryGetProperty("targets", out var tEl) && tEl.ValueKind == JsonValueKind.String
                    ? tEl.GetString()! : "none";
                string etgt0 = spEl.TryGetProperty("effects", out var e0s) && e0s.ValueKind == JsonValueKind.Array && e0s.GetArrayLength() > 0
                    && e0s[0].ValueKind == JsonValueKind.Object && e0s[0].TryGetProperty("target", out var e0t) && e0t.ValueKind == JsonValueKind.String ? e0t.GetString()! : "";
                if (!spEl.TryGetProperty("effects", out var eEl) || eEl.ValueKind != JsonValueKind.Array
                    || (eEl.GetArrayLength() != DslVocabulary.EffectsFor("spell") && !(v06Words && dslMinor >= DslVocabulary.Batch5bMinor
                        && eEl.GetArrayLength() >= 2 && eEl.GetArrayLength() <= DslVocabulary.EffectListMaxAt(dslMinor)))) // 0.3.51: lists of 3 from v0.35
                    bad = "spell needs exactly 1 effect in Phase 2";
                else if (v06Words && DescribedTargets.MarkedList(eEl))
                { // D127 (115.1, 601.2c): any permanent, as its one effect's target describes it
                    spellList = DescribedTargets.Lower(eEl[0], out string? dwhy);
                    if (spellList is not { } dl) bad = dwhy;
                    else { effect = CardEffect.EffectList; targetsRequired = 1; targetType = "permanent"; spellTargetWord = "targetPermanent"; describedTarget = dl[0].TargetQuality; }
                }
                else if (v06Words && dslMinor >= DslVocabulary.MinorOf(DslVocabulary.Batch11Since) && (AbilityShapes.Of("spell", eEl, tgt, asMode) is { } || asMode))
                { // a shape judged whole, or a mode: always a list, targeted by its `targets` word (700.2)
                    string? mwhy = null;
                    spellList = AbilityShapes.Of("spell", eEl, tgt, asMode) is { } ws ? AbilityShapes.Lower(ws, eEl) : TryEffectList(eEl, "spell", out mwhy, id, oracleId, extra);
                    if (spellList is { } tl) // D108: a token made in a shape judged whole is registered as any other
                        for (int ti = 0; ti < tl.Length && bad == null; ti++)
                            if (tl[ti] is { Effect: CardEffect.CreateToken, TokenId: null }) { if (TryTokenDef(eEl[ti], id, oracleId, extra, out string? tkId, out string? tkWhy)) spellList = spellList.Value.SetItem(ti, tl[ti] with { TokenId = tkId }); else bad = "createToken: " + tkWhy; }
                    if (spellList == null) bad = mwhy;
                    else if (AbilityShapes.UpToOf(eEl) is { } upTo) { effect = CardEffect.EffectList; targetsRequired = 1; targetType = "permanent"; spellTargetWord = tgt; anyNumberOfTargets = true; upToTargets = upTo; } // D96
                    else if (tgt == "targetAny") { effect = CardEffect.DamageAny; targetsRequired = 1; targetType = "any"; }
                    else if (StackCopies.IsWord(tgt)) { effect = CardEffect.EffectList; targetsRequired = 1; targetType = tgt; } // D116
                    else if (tgt == DslVocabulary.TargetCardInGraveyard) { effect = CardEffect.EffectList; targetsRequired = 1; targetType = "card"; graveyardTarget = spellList.Value[0].GroupSelector; }
                    else { effect = CardEffect.EffectList; targetsRequired = tgt == "none" ? 0 : 1; targetType = tgt == "none" ? "" : "permanent"; spellTargetWord = tgt == "none" ? null : tgt; }
                }
                else if (eEl.GetArrayLength() >= 2 && (spellList = TryEffectList(eEl, "spell", out string? lwhy, id, oracleId, extra)) == null)
                    bad = lwhy; // 0.3.46 (v0.30, D81): the list's effects, lowered for the runner; the first effect is also parsed below (targets)
                else if (v06Words && dslMinor >= DslVocabulary.Batch6bMinor && UsesBatch6bListShape(eEl))
                { // 0.3.51 (v0.35, E6b): a list (or a one-effect list) with an E6b shape: targeted by the spell's `targets` word alone (I21)
                    string? swhy = null;
                    spellList ??= TryEffectList(eEl, "spell", out swhy, id, oracleId, extra);
                    if (spellList == null) bad = swhy;
                    else { effect = CardEffect.EffectList; targetsRequired = tgt == "none" ? 0 : 1; targetType = tgt == "none" ? "" : "permanent";
                        spellTargetWord = tgt == "none" ? null : tgt; }
                }
                else if (spellList is { } sl7 && sl7.Any(x => x.Effect == CardEffect.Search) && (sl7[0].Effect == CardEffect.Search || !DslVocabulary.SearchControllerTargets.Contains(tgt)))
                    bad = "a list's search by the target's controller needs a permanent target and an earlier effect"; // 0.3.53 (v0.36, E7a)
                // G1: the two new spell words exist only for v0.6+ input (V06OnlyShorthands), like AE's equip target.
                else if (!v06Words && (DslVocabulary.G1SpellWords.Contains(tgt) || DslVocabulary.G1SpellWords.Contains(etgt0)))
                    bad = $"spell word '{(DslVocabulary.G1SpellWords.Contains(tgt) ? tgt : etgt0)}' needs a v0.6+ file (schemaVersion 0.14 or later)";
                // 0.3.47 (v0.31): the destroy words exist for v0.6+ input only (and from v0.31: the checker gates the minor), as G1's do.
                else if (!v06Words && (DslVocabulary.TargetWordsSince.ContainsKey(tgt) || DslVocabulary.TargetWordsSince.ContainsKey(etgt0)))
                    bad = $"spell word '{(DslVocabulary.TargetWordsSince.ContainsKey(tgt) ? tgt : etgt0)}' needs a v0.6+ file (schemaVersion 0.31 or later)";
                // 0.3.35: pump and grantKeyword are v0.7+ effect nodes (manifest v06.effects[node].since); a pre-0.6 spell never carries them.
                else if (!v06Words && eEl[0].ValueKind == JsonValueKind.Object && eEl[0].TryGetProperty("node", out var vn0) && vn0.ValueKind == JsonValueKind.String
                         && DslVocabulary.V06OnlySpellNodes.Contains(vn0.GetString()!) && DslVocabulary.SpellTripleSet.Contains((vn0.GetString()!, etgt0, tgt)))
                    bad = $"spell effect node '{vn0.GetString()}' needs a v0.6+ file (schemaVersion 0.7 or later)";
                else if (spellList != null && etgt0 == "targetCreatureYouControl")
                { // 0.3.49 (v0.33, D84): the blink list's exile of "[any number of] target creature[s] you control" (Cloudshift, Eerie Interlude)
                    if (tgt != "targetCreatureYouControl") bad = "the blink list needs spell targets 'targetCreatureYouControl'";
                    else { effect = CardEffect.MoveZoneTo; targetsRequired = 1; targetType = "creatureYouControl"; moveDestination = Zone.Exile;
                        anyNumberOfTargets = eEl[0].TryGetProperty("targetQuantity", out var tqEl) && tqEl.ValueKind == JsonValueKind.String && tqEl.GetString() == "anyNumber"; }
                }
                else if (eEl[0].ValueKind == JsonValueKind.Object && eEl[0].TryGetProperty("node", out var sn0) && sn0.ValueKind == JsonValueKind.String && sn0.GetString() == "search")
                { // I (0.3.16, v0.15): a search spell (Cultivate, Rampant Growth, Sylvan Tutor, ...); the node exists only in v0.15+ files
                    if (!v06Words || tgt != "none") bad = "spell effect node 'search' needs a v0.15 file and no spell targets";
                    else if (!TrySearchSpec(eEl[0], out var ssp, out var sw)) bad = sw;
                    else { effect = CardEffect.Search; search = ssp; }
                }
                else if (v06Words && dslMinor >= DslVocabulary.Batch6a4Minor && !TestE6cNoScrySpellList && tgt == "none" && eEl[0].ValueKind == JsonValueKind.Object
                         && eEl[0].TryGetProperty("node", out var scn0) && scn0.ValueKind == JsonValueKind.String
                         && (scn0.GetString() is "scry" or "exileTop" or CastFree.Node || scn0.GetString() == "discard" && dslMinor >= 50 && eEl.GetArrayLength() > 1 || scn0.GetString() == "additionalLand" && dslMinor >= DslVocabulary.Batch8aMinor)) // E8a row 8: Explore
                { // 0.3.52 (E6c; 701.22a): a spell list that starts with scry (Opt, Preordain, Foresee) or is scry alone: a list shape like any other,
                  // so TrySpellEffect (single effects) is not asked about a node it has never owned
                    string? scwhy = null;
                    spellList ??= TryEffectList(eEl, "spell", out scwhy, id, oracleId, extra);
                    if (spellList == null) bad = scwhy;
                    else { effect = CardEffect.EffectList; targetsRequired = 0; targetType = ""; spellTargetWord = null; }
                }
                else if (v06Words && dslMinor >= DslVocabulary.Batch3Minor && eEl[0].ValueKind == JsonValueKind.Object && eEl[0].TryGetProperty("node", out var gn0)
                         && gn0.ValueKind == JsonValueKind.String && gn0.GetString() == "damage" && GroupTargetOf(eEl[0], etgt0) is string sgs)
                { // 0.3.38 (v0.27, §5; ruling 41a321a Q6): damage to each [selector], the one general path; the alias word included
                    int gav = eEl[0].TryGetProperty("amount", out var gaEl) && gaEl.TryGetInt32(out int gan) ? gan : 0;
                    effectAmount = ComputedOfAny(eEl[0]);
                    if (tgt != "none") bad = "damage to each [selector] takes no spell targets";
                    else if (gav < 1 && effectAmount == null) bad = "damage needs amount >= 1";
                    else { effect = CardEffect.DamageAny; effectValue = gav; effectGroupSelector = sgs;
                        effectTargetPlayer = etgt0 == DslVocabulary.EachCreatureOpponentsControl ? etgt0 : null; } // the alias keeps its word (Describe)
                }
                else if (!TrySpellEffect(eEl[0], tgt, isSpellCard, id, oracleId, extra, out CardEffect ef, out int ev,
                    out int tr, out string tt, out string? tp, out string? tok, out string? ck,
                    out Zone? md, out bool mtt, out string? cnt, out List<string>? cek, out List<string>? cet, out int cpl, out string? ew)) bad = ew;
                else { effect = ef; effectValue = ev; targetsRequired = tr; targetType = tt; effectTargetPlayer = tp; tokenId = tok; counterKind = ck; moveDestination = md; moveToLibraryTop = mtt; copyNewTargets = cnt; copyExceptKw = cek; copyExceptTy = cet; copyPlus = cpl;
                    effectAmount = ComputedOfAny(eEl[0]); // 0.3.25 (v0.18)
                    if (ef == CardEffect.CreateToken && spellList is { } stl && stl[0].TokenId is string ltok && tok != null && tok != ltok)
                    { // 0.3.50: a list that starts with createToken (Imperial Oath) registered its token once already; keep that one, drop the twin
                        extra.RemoveAll(d => d.Id == tok); tokenId = ltok; }
                    if (ef == CardEffect.GrantKeyword) grantedKeywords = GrantedKeywordsOf(eEl[0]);
                    if (ef == CardEffect.Pump && SpellPumpOf(eEl[0], out int spp, out int spt)) spellPump = (spp, spt);
                    if (tp == DslVocabulary.EachCreatureOpponentsControl) effectGroupSelector = V06Tables.Default.Shorthands["target"][tp]; } // 0.3.38: the alias, one path
            }
        }

        if (c.TryGetProperty("layout", out var layEl) && layEl.ValueKind == JsonValueKind.String
            && (!DslVocabulary.LayoutSet.Contains(layEl.GetString()!) || (layEl.GetString() == DslVocabulary.AdventureLayout && dslMinor < DslVocabulary.AdventureMinor)
                || (layEl.GetString() == Prepared.Layout && dslMinor < Prepared.Minor)
                || layEl.GetString() == DslVocabulary.DfcLayout)) // 0.3.38: a dfc card is split into its faces before this parser (ParseCardV06)
            bad ??= $"layout '{layEl.GetString()}' (multi-face) not implemented in Phase 2";
        foreach (var key in DslVocabulary.UnsupportedCardKeys)
            if (c.TryGetProperty(key, out _))
                bad ??= key == "modes" ? "modal spells not implemented in Phase 2"
                    : $"layout '{(c.TryGetProperty("layout", out var l2) ? l2.GetString() : "?")}' (multi-face) not implemented in Phase 2";

        string typeLine = (legendary ? "Legendary " : "") + (basic ? "Basic " : "")
            + string.Join(" ", types) + (subtypes.Count > 0 ? " — " + string.Join(" ", subtypes) : "");
        string text = c.TryGetProperty("text", out var txEl) && txEl.ValueKind == JsonValueKind.String
            ? txEl.GetString()! : "";
        bool entersTapped = c.TryGetProperty("entersTapped", out var etEl)
            && etEl.ValueKind == JsonValueKind.True;

        // F (0.3.13, CR 716.2): the Adventure is a second definition, parsed by this same path as any instant or sorcery (I9).
        string? adventureId = null;
        if (bad == null && dslMinor >= DslVocabulary.AdventureMinor && c.TryGetProperty("adventure", out var advEl) && advEl.ValueKind == JsonValueKind.Object)
        {
            var an = System.Text.Json.Nodes.JsonNode.Parse(advEl.GetRawText())!.AsObject();
            an["id"] = id + "::adventure"; an["oracleId"] = oracleId + "::adventure";
            using var ad = JsonDocument.Parse(an.ToJsonString());
            var advDef = ParseCard(ad.RootElement.Clone(), new HashSet<string>(StringComparer.OrdinalIgnoreCase), extra, v06Words: v06Words, dslMinor: dslMinor);
            if (!advDef.Supported) bad = $"adventure: {advDef.UnsupportedReason}";
            else { extra.Add(advDef with { AdventureOf = id }); adventureId = advDef.Id; }
        }
        // D119 (723.1, 723.2): the prepare spell is a second definition by the same path.
        string? prepareId = null;
        if (bad == null && dslMinor >= Prepared.Minor && c.TryGetProperty(Prepared.Layout, out var preEl) && preEl.ValueKind == JsonValueKind.Object)
        {
            var pn = System.Text.Json.Nodes.JsonNode.Parse(preEl.GetRawText())!.AsObject();
            pn["id"] = id + Prepared.Suffix; pn["oracleId"] = oracleId + Prepared.Suffix;
            using var pd = JsonDocument.Parse(pn.ToJsonString());
            var preDef = ParseCard(pd.RootElement.Clone(), new HashSet<string>(StringComparer.OrdinalIgnoreCase), extra, v06Words: v06Words, dslMinor: dslMinor);
            if (!preDef.Supported) bad = $"prepare: {preDef.UnsupportedReason}";
            else { extra.Add(preDef with { PrepareOf = id }); prepareId = preDef.Id; }
        }

        // H1 (0.3.15, walkthrough 2026-11-27 §4, ruling 2b38e8b Q2): a spelled-out legacy land ability whose color is the symbol of a
        // basic land type the card prints is that type's intrinsic ability written out (305.6): folded, so it is never doubled and
        // it follows the derived type (305.7). Any other color or shape stays rules text.
        // 0.3.48 (v0.32, D83; 601.2b, 601.2f, 118.8): a spell's additional cost, "discard N cards" (the checker allows exactly one entry).
        int spellDiscard = 0;
        if (c.TryGetProperty("spell", out var acSp) && acSp.ValueKind == JsonValueKind.Object && acSp.TryGetProperty("additionalCosts", out var acEl))
        {
            if (!v06Words || dslMinor < DslVocabulary.Batch6a2Minor) bad ??= $"spell field 'additionalCosts' needs a v0.6+ file (schemaVersion {DslVocabulary.Batch6a2Since} or later)";
            else if (acEl.ValueKind != JsonValueKind.Array || acEl.GetArrayLength() != 1 || acEl[0].ValueKind != JsonValueKind.Object
                || !acEl[0].TryGetProperty("cost", out var acK) || acK.GetString() != "discard" || acEl[0].TryGetProperty("selector", out _))
                bad ??= "spell additionalCosts: only one 'discard' cost without a selector is implemented";
            else
            {
                spellDiscard = acEl[0].TryGetProperty("count", out var acN) && acN.TryGetInt32(out int acn) ? acn : 1;
                if (spellDiscard < 1) bad ??= "spell additionalCosts: discard needs count >= 1";
            }
        }
        bool producesIsIntrinsic = produces is ManaColor pc && types.Contains("Land")
            && subtypes.Any(st => EffectHooks.BasicLandTypeColor(st) == pc)
            && (EffectHooks.TestHAblation & EffectHooks.HAblation.NoFold) == 0;
        // D98 (303.4a): an Aura spell has one target, what its enchant ability names.
        string? enchant = v06Words && c.TryGetProperty(AuraRules.CardKey, out var enEl) ? enEl.GetString() : null;
        if (enchant != null) { targetsRequired = 1; targetType = "permanent"; }
        return new CardDefinition(id, name, typeLine, cost, power, toughness, text,
            basic, produces, entersTapped, effect, effectValue, targetsRequired, targetType,
            legendary, trigs, statics, keywords, ward, oracleId,
            bad == null, bad, effectTargetPlayer, tokenId, counterKind, moveDestination, moveToLibraryTop, sdefs,
            new List<string>(types), Changeling.Mark(subtypes, keywords),
            (TestDLoaderAblation & DLoaderAblation.ColorsFromIdentity) != 0 ? StrList(c, "colorIdentity") : PrintedColors.Of(cost, indicator), Sagas.Lower(Planeswalkers.Lower(Riot.Lower(rdefs, keywords), bad == null && isPlaneswalker ? IntProp(c, Planeswalkers.Field) : null), trigs),
            copyExceptKw, copyExceptTy, copyPlus, copyNewTargets, bad != null ? forcedCause : null, acts, adventureId, GrantedKeywords: grantedKeywords, GrantedAbilities: granted,
            Search: search, ProducesIsIntrinsic: producesIsIntrinsic, CostModifiers: cmods, FreeWithCommander: freeCmd, SelfCostModifier: selfCm,
            ColorIdentity: StrList(c, "colorIdentity"), EffectAmount: effectAmount,
            SpellPumpPower: spellPump?.P ?? 0, SpellPumpToughness: spellPump?.T ?? 0, EffectGroupSelector: effectGroupSelector, SpellEffects: spellList,
            RuleStatics: ruleStatics) { PrepareId = prepareId, SneakCost = bad == null ? sneak : null, SpellDiscardCount = spellDiscard, Loyalty = bad == null && isPlaneswalker ? IntProp(c, Planeswalkers.Field) : null, AnyNumberOfTargets = anyNumberOfTargets, UpToTargets = upToTargets, SpellTargetWord = spellTargetWord, TargetQuality = graveyardTarget ?? describedTarget, EnchantSelector = enchant,
                AttachOnlyTo = v06Words && dslMinor >= DslVocabulary.MinorOf(EquipmentRules.Since) && c.TryGetProperty(EquipmentRules.Field, out var aoEl) ? aoEl.GetRawText() : null }; // D103
    }

    /// <summary>0.3.42 (v0.28, D77): a rule static (no layer). attackCost: "creatures can't attack you unless their controller pays
    /// [cost] for each creature they control that's attacking you" (508.1d, 508.1h): affected each creature, defender you, while the
    /// source remains; the cost may hold Phyrexian symbols (107.4f).</summary>
    private static bool TryRuleStatic(JsonElement a, int dslMinor, out RuleStaticDef? rs, out string why)
    {
        rs = null; why = "";
        string node = a.GetProperty("static").GetString()!;
        if (dslMinor < DslVocabulary.Batch4Minor) { why = $"static '{node}' needs schema 0.28"; return false; }
        string Str(string f) => a.TryGetProperty(f, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()! : "";
        switch (node)
        {
            case "attackCost":
                if (Str("target") != "eachCreature") { why = "attackCost affects each creature only (its affected selector)"; return false; }
                if (Str("defender") != "you" && !(Str("defender") == Planeswalkers.Covers && dslMinor >= DslVocabulary.MinorOf(Planeswalkers.Since))) { why = $"attackCost: defender 'you' or '{Planeswalkers.Covers}' only"; return false; }
                // E8a row 2: "as long as you have an enduring story" (Dain), the one condition read (V06Tables.RuleStaticConditions).
                string? aw = Str("duration") == "asLongAs" && Str("whileV06") is { Length: > 0 } wj && V06Tables.IsRuleStaticWhile(wj) ? wj : null;
                if (aw == null && Str("duration") != "whileSourceRemains") { why = "attackCost: duration whileSourceRemains, or asLongAs with enduringStory, only"; return false; }
                if (aw == null && (a.TryGetProperty("while", out _) || a.TryGetProperty("whileV06", out _))) { why = "attackCost with this while condition not implemented"; return false; }
                ManaCost cost;
                try { cost = ManaCost.Parse(Str("cost")); } catch (FormatException fe) { why = $"attackCost cost: {fe.Message}"; return false; }
                if (cost.IsZero) { why = "attackCost needs a non-zero cost"; return false; }
                rs = new RuleStaticDef("attackCost", cost, Str("defender"), While: aw, Per: a.TryGetProperty("per", out var per) ? per.GetRawText() : null); // E10 (508.1h): counted
                return true;
            case "cantCast": // 0.3.42 (§4; 101.2): "Each player can't cast more than one spell each turn." (Rule of Law)
                if (a.TryGetProperty("affected", out _)) { why = "cantCast names its players in `players`, not `affected`"; return false; }
                if (Str("players") != "eachPlayer") { why = "static cantCast: players 'eachPlayer' only"; return false; }
                if (!(a.TryGetProperty("moreThan", out var mt) && mt.TryGetInt32(out int more) && more >= 1)) { why = "static cantCast needs moreThan >= 1"; return false; }
                if (Str("duration") != "whileSourceRemains") { why = "cantCast: duration whileSourceRemains only"; return false; }
                if (a.TryGetProperty("while", out _) || a.TryGetProperty("whileV06", out _)) { why = "cantCast with a while condition not implemented"; return false; }
                rs = new RuleStaticDef("cantCast", null, "eachPlayer", more);
                return true;
            case "castAsThoughFlash": // E8a row 7 (601.3b, 702.8a): "You may cast Aura and Equipment spells as though they had flash." (Sigarda's Aid)
                if (dslMinor < int.Parse(DslVocabulary.Batch8aSince.Split('.')[1])) { why = $"static 'castAsThoughFlash' needs schema {DslVocabulary.Batch8aSince}"; return false; }
                if (Str("players") != "you") { why = "castAsThoughFlash: players 'you' only"; return false; }
                if (Str("duration") != "whileSourceRemains") { why = "castAsThoughFlash: duration whileSourceRemains only"; return false; }
                if (new[] { "affected", "target", "while", "whileV06", "zone" }.Any(f => a.TryGetProperty(f, out _))) { why = "castAsThoughFlash takes no affected, while or zone"; return false; }
                if (!a.TryGetProperty("spells", out var csp) || csp.ValueKind != JsonValueKind.Object || Selectors.Parse(csp).Of != "spell") { why = "castAsThoughFlash needs `spells`, a selector of: spell"; return false; }
                rs = new RuleStaticDef("castAsThoughFlash", null, "you", Spells: csp.GetRawText());
                return true;
            case DslVocabulary.CastForManaValue: // D101 (118.9): Kentaro, the Smiling Cat
                if (dslMinor < DslVocabulary.MinorOf(DslVocabulary.Batch12Since)) { why = $"static '{node}' needs schema {DslVocabulary.Batch12Since}"; return false; }
                if (Str("players") != "you" || Str("duration") != "whileSourceRemains" || V06Tables.RuleStaticWithout[node].Append("target").Append("whileV06").Any(f => a.TryGetProperty(f, out _))) { why = $"{node}: players 'you', for as long as its source remains, without affected, while or zone, only"; return false; }
                if (!a.TryGetProperty("spells", out var msp) || msp.ValueKind != JsonValueKind.Object || Selectors.Parse(msp).Of != "spell") { why = $"{node} needs `spells`, a selector of: spell"; return false; }
                rs = new RuleStaticDef(node, null, "you", Spells: msp.GetRawText());
                return true;
            case "extraTrigger": // E8a row 10 (603.2d): "If a triggered ability of a Dwarf you control triggers, it triggers an additional time." (Bifur)
                if (dslMinor < DslVocabulary.Batch8aMinor) { why = $"static 'extraTrigger' needs schema {DslVocabulary.Batch8aSince}"; return false; }
                if (!Str("target").StartsWith("{", StringComparison.Ordinal)) { why = "extraTrigger needs `affected`, the permanents whose triggered abilities it is about (filteredAffected)"; return false; }
                string? ew = Str("duration") == "asLongAs" && Str("whileV06") is { Length: > 0 } ej && V06Tables.IsRuleStaticWhile(ej) ? ej : null;
                if (ew == null && (Str("duration") != "whileSourceRemains" || a.TryGetProperty("while", out _) || a.TryGetProperty("whileV06", out _))) { why = "extraTrigger: duration whileSourceRemains, or asLongAs with enduringStory, only"; return false; }
                if (a.TryGetProperty("zone", out _)) { why = "extraTrigger takes no zone"; return false; }
                rs = new RuleStaticDef("extraTrigger", null, null, While: ew, Affected: Str("target"));
                return true;
            case CantBeCountered.Node: // D106 (101.2): Rhythm of the Wild
                if (dslMinor < DslVocabulary.MinorOf(CantBeCountered.Since)) { why = $"static '{node}' needs schema {CantBeCountered.Since}"; return false; }
                rs = CantBeCountered.Of(a); why = rs == null ? CantBeCountered.Refused : "";
                return rs != null;
            case GraveyardStatic.Node: // D113 (601.3, 122.1h)
                if (dslMinor < DslVocabulary.MinorOf(GraveyardStatic.Since)) { why = $"static '{node}' needs schema {GraveyardStatic.Since}"; return false; }
                rs = GraveyardStatic.Of(a); why = rs == null ? GraveyardStatic.Refused : "";
                return rs != null;
            case LibraryTop.Cast: // D110 (601.3)
                if (dslMinor < DslVocabulary.MinorOf(LibraryTop.Since)) { why = $"static '{node}' needs schema {LibraryTop.Since}"; return false; }
                rs = LibraryTop.CastOf(a); why = rs == null ? LibraryTop.CastRefused : "";
                return rs != null;
            case WholeStatics.AttackLimit or WholeStatics.LoyaltyAtInstantSpeed or WholeStatics.ExtraDice or LibraryTop.See or AttackDuties.IfAble: // D108, D109, D110, D117
                if (dslMinor < DslVocabulary.MinorOf(WholeStatics.SinceOf(node))) { why = $"static '{node}' needs schema {WholeStatics.SinceOf(node)}"; return false; }
                rs = WholeStatics.Of(node, a); why = rs == null ? WholeStatics.Refused(node) : "";
                return rs != null;
            case LegendRule.Node: // D104 (704.5j)
                if (dslMinor < DslVocabulary.MinorOf(LegendRule.Since)) { why = $"static '{node}' needs schema {LegendRule.Since}"; return false; }
                if (Str("duration") != "whileSourceRemains" || V06Tables.RuleStaticWithout[node].Append("whileV06").Any(f => a.TryGetProperty(f, out _)) || Str("target") is not { Length: > 0 } lt || lt[0] != '{') { why = LegendRule.Refused; return false; }
                rs = new RuleStaticDef(node, null, null, Affected: lt);
                return true;
            case "freeFirstEquip": case "equipAtInstantSpeed": // E9a rows 1-2 (118.9, 702.6a, 602.5d)
                if (dslMinor < 40) { why = $"static '{node}' needs schema {DslVocabulary.Batch9aSince}"; return false; }
                string? qw = Str("duration") == "asLongAs" ? Str("whileV06") : "";
                if (E9aLists.WhyNotEquipStatic(node, Str("players"), Str("duration"), qw, a.TryGetProperty("zone", out _) || a.TryGetProperty("affected", out _) || a.TryGetProperty("target", out _)) is { } qy) { why = qy; return false; }
                rs = new RuleStaticDef(node, null, "you", While: qw.Length > 0 ? qw : null);
                return true;
            case "noMaximumHandSize": // 0.3.42 (§8; 402.2, 514.1): "You have no maximum hand size." (Reliquary Tower)
                if (Str("target") != "you") { why = "noMaximumHandSize affects you only (its affected selector)"; return false; }
                if (Str("duration") != "whileSourceRemains") { why = "noMaximumHandSize: duration whileSourceRemains only"; return false; }
                if (a.TryGetProperty("while", out _) || a.TryGetProperty("whileV06", out _)) { why = "noMaximumHandSize with a while condition not implemented"; return false; }
                rs = new RuleStaticDef("noMaximumHandSize", null, "you");
                return true;
            default:
                why = $"static '{node}' not implemented"; return false;
        }
    }

    /// <summary>0.3.25 (v0.18): the computed amount the reducer moved out of <paramref name="slot"/> (`computedAmounts.&lt;slot&gt;`), if any.</summary>
    internal static ComputedAmount? ComputedOf(JsonElement e, string slot)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("computedAmounts", out var cm) && cm.ValueKind == JsonValueKind.Object
            && cm.TryGetProperty(slot, out var a)
            && !(a.TryGetProperty("kind", out var ak) && ak.ValueKind == JsonValueKind.String && ak.GetString() == "eventAmount") // 0.3.37: stamped from the event (AmountFromEvent)
            ? ComputedAmount.FromJson(a) : null;
    /// <summary>The effect's one amount slot (`amount` or `count`; manifest `amount.computedSlots`).</summary>
    internal static ComputedAmount? ComputedOfAny(JsonElement e) => ComputedOf(e, "amount") ?? ComputedOf(e, "count") ?? ComputedOf(e, "manaValue"); // D100: castFree

    /// <summary>0.3.46 (v0.30, walkthrough 2026-12-18-batch5 §4-5, D81; 608.2c): a spell's or triggered ability's list of effects, each
    /// one of DslVocabulary.EffectListShapes[kind] (node.word), lowered for the one effect runner (RunAbilityEffects). Flags optional,
    /// ifYouDid and ifYouDidNot ride on each effect. Every rule here repeats a checker rule.</summary>
    internal static ImmutableArray<AbilityEffect>? TryEffectList(JsonElement effects, string kind, out string? why,
        string cardId = "", string oracleId = "", List<CardDefinition>? extra = null)
    {
        why = null;
        var list = ImmutableArray.CreateBuilder<AbilityEffect>();
        foreach (var e in effects.EnumerateArray())
        {
            string node = e.TryGetProperty("node", out var nEl) && nEl.ValueKind == JsonValueKind.String ? nEl.GetString()! : "";
            string word = ListWordOf(e, kind, out string? groupSel);
            if (!DslVocabulary.EffectListShapes.TryGetValue(kind, out var shapes) || !shapes.Contains(node + "." + word))
            { why = $"{kind} effect list: '{node}' with target '{word}' not implemented"; return null; }
            int n = e.TryGetProperty(node is "draw" or "discard" or "createToken" or "scry" or "addCounters" or "additionalLand" or "exileTop" ? "count" : "amount", out var aEl) && aEl.TryGetInt32(out int av) ? av : node is "draw" or "discard" or "createToken" or "scry" ? 1 : 0;
            string? tokId = null;
            if (node == "createToken")
            {
                if (extra == null) { why = $"{kind} effect list: createToken: no token registry"; return null; }
                if (!TryTokenDef(e, cardId, oracleId, extra, out tokId, out string? terr)) { why = $"{kind} effect list: createToken: {terr}"; return null; }
                if (n < 1 && ComputedOfAny(e) == null && !EventReferences.CountsThatMuch(e)) { why = "createToken needs count >= 1"; return null; }
            }
            if (node == "discard" && n < 1) { why = "discard needs count >= 1"; return null; }
            var amt = ComputedOfAny(e) ?? (EventReferences.CountsThatMuch(e) ? new ComputedAmount("eventAmount") : null); // E10: "that many", stamped when the trigger is queued
            if (word == "target" && !V06Tables.ListTargetEffectOk(e)) { why = $"{kind} effect list: '{node}' on a chosen target not implemented in this shape"; return null; }
            SearchSpec? srch = null;
            if (node == "search" && !TrySearchSpec(e, out srch, out string? srWhy, "targetController")) { why = srWhy; return null; } // 0.3.53
            if (node is "draw" or "gainLife" or "loseLife" or "damage" or "scry" or "addCounters" or "additionalLand" or "exileTop" && n < 1 && amt == null) { why = $"{node} needs an amount >= 1"; return null; }
            string? EStr(string f) => e.TryGetProperty(f, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            AbilityEffect? ae = (node, word) switch
            {
                // 0.3.49 (v0.33, D84; 400.7, 610.3): "return that card / those cards to the battlefield under your / their owner's control",
                // now or at the beginning of the next end step (603.7); what the previous effect moved, found by its move events.
                ("moveZone", ZoneReturnWords.MovedByPreviousEffect) => EStr("destination") == "battlefield" && EStr("under") is "you" or "owner"
                    && EStr("delayUntil") is null or "endStep"
                    ? new AbilityEffect(CardEffect.MoveZoneTo, 0, 0, "", null, null, word, Destination: Zone.Battlefield, Under: EStr("under"),
                        DelayUntil: EStr("delayUntil") == "endStep" ? TurnStep.End : null)
                    : null,
                ("moveZone", "targetCreatureYouControl") => EStr("destination") == "exile"
                    ? new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "creatureYouControl", null, null, word, Destination: Zone.Exile) : null,
                ("moveZone", _) => (e.TryGetProperty("destination", out var dEl) && dEl.ValueKind == JsonValueKind.String ? dEl.GetString() : null) switch
                {
                    "exile" => new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "creature", null, null, word, Destination: Zone.Exile),
                    "graveyard" => new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "creature", null, null, word, Destination: Zone.Graveyard),
                    "hand" => new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "creature", null, null, word, Destination: Zone.Hand),
                    _ => null,
                },
                // 0.3.53 (v0.36, E7a, D87): the ability's chosen target (its selector is the trigger's TargetSpec), and "its controller may search"
                ("tap", _) => new AbilityEffect(CardEffect.TapTarget, 0, 1, "permanent", null, null, word),
                ("addCounters", _) => new AbilityEffect(CardEffect.AddCounters, n, 1, "permanent", null, "p1p1", word),
                ("choose", _) => EStr("choice") is string chk && DslVocabulary.EntryChooseKinds.Contains(chk) ? new AbilityEffect(CardEffect.ChooseWord, 0, 0, "", null, null, chk) : null, // E8b
                ("pay", _) => E8bLists.PayOf(e, out why), // E8b
                ("reflexive", _) => E8bLists.WhenPaidOf(e, out why), // E8b (603.12)
                ("lookTop", _) => E8bLists.LookTopOf(e, out why), // E8b
                ("search", _) => new AbilityEffect(CardEffect.Search, 0, 0, "", null, null, word, Search: srch),
                ("destroy", "group") => new AbilityEffect(CardEffect.DestroyGroup, 0, 0, "", null, null, word, GroupSelector: groupSel), // E9b (701.8)
                ("destroy", _) => new AbilityEffect(CardEffect.DestroyTargetCreature, 0, 1, word is "targetPermanent" or "targetArtifact" or "targetEnchantment" ? "permanent" : "creature", null, null, word),
                ("discard", _) => new AbilityEffect(CardEffect.Discard, n, 0, "", "you", null, word), // 0.3.48 (701.9)
                (CastFree.Node, _) => CastFree.Of(e, amt, out why), // D100 (608.2g)
                ("exileTop", _) => new AbilityEffect(CardEffect.ExileTop, n, 0, "", "you", null, EStr("play") ?? ""), // D99
                ("delayed", _) => PlayFromExile.DelayedOf(e, out why), // D99 (603.7)
                ("scry", _) => new AbilityEffect(CardEffect.Scry, n, 0, "", "you", null, word), // 0.3.50 (v0.34; 701.22a)
                ("additionalLand", _) => new AbilityEffect(CardEffect.AdditionalLand, n, 0, "", "you", null, word), // E8a row 8 (305.2)
                ("createToken", _) => new AbilityEffect(CardEffect.CreateToken, n, 0, "", word == "you" ? "you" : null, null, word, TokenId: tokId,
                    Tapped: e.TryGetProperty("tapped", out var tpEl) && tpEl.ValueKind == JsonValueKind.True), // 0.3.48
                ("damage", _) => new AbilityEffect(CardEffect.DamageAny, n, 1, "any", null, null, word),
                ("draw", _) => new AbilityEffect(CardEffect.DrawCards, n, 0, "", "you", null, word),
                ("gainLife", _) => new AbilityEffect(CardEffect.GainLife, n, 0, "", word == "you" ? "you" : null, null, word),
                ("loseLife", _) => new AbilityEffect(CardEffect.LoseLife, n, 0, "", "you", null, word),
                ("sacrifice", _) => new AbilityEffect(CardEffect.Sacrifice, 0, 0, "", null, null, word),
                // 0.3.51 (v0.35, E6b; 611.2a, 611.2c, 613.1f, 613.4c): until end of turn on the spell's target, a group (locked as it begins) or the
                // trigger object; untap a group (701.26b); a roll (706) with its results table (D86).
                ("grantKeyword", _) or ("pump", _) when ListDuration(e) is not string => null,
                ("grantKeyword", _) => GrantedKeywordsOf(e) is { Count: > 0 } gks
                    ? new AbilityEffect(CardEffect.GrantKeyword, 0, word.StartsWith("target", StringComparison.Ordinal) ? 1 : 0, word.StartsWith("target", StringComparison.Ordinal) ? "permanent" : "",
                        null, null, word, Keyword: gks[0], Keywords: gks.ToImmutableArray(), Duration: "untilEndOfTurn", GroupSelector: groupSel) : null,
                ("pump", _) => new AbilityEffect(CardEffect.Pump, 0, word.StartsWith("target", StringComparison.Ordinal) ? 1 : 0, word.StartsWith("target", StringComparison.Ordinal) ? "creature" : "",
                    null, null, word, Power: PumpInt(e, "power"), Toughness: PumpInt(e, "toughness"), Duration: "untilEndOfTurn", GroupSelector: groupSel,
                    PowerAmount: ComputedOf(e, "power"), ToughnessAmount: ComputedOf(e, "toughness")),
                ("untap", "group") => new AbilityEffect(CardEffect.UntapGroup, 0, 0, "", null, null, word, GroupSelector: groupSel),
                ("rollDice", _) => new AbilityEffect(CardEffect.RollDice, e.TryGetProperty("count", out var rcEl) && rcEl.TryGetInt32(out int rc) ? rc : 1, 0, "", "you", null, word,
                    Sides: e.TryGetProperty("sides", out var rsEl) && rsEl.TryGetInt32(out int rs) ? rs : 0),
                _ => null,
            };
            if (ae == null) { why ??= $"{kind} effect list: '{node}' not implemented in this shape"; return null; }
            if (node == "damage" && word == "targetCreatureYouControl") ae = ae with { TargetType = "creature" }; // 0.3.51 (Rile)
            if (node == "rollDice" && e.TryGetProperty("results", out var resEl))
            { // 0.3.51 (v0.35, D86; 706.3a): each row is a list of the same ability kind
                var rows = ImmutableArray.CreateBuilder<DiceRow>();
                foreach (var r in resEl.EnumerateArray())
                {
                    var rl = TryEffectList(r.GetProperty("effects"), kind, out string? rwhy, cardId, oracleId, extra);
                    if (rl == null) { why = $"results row: {rwhy}"; return null; }
                    if (rl.Value.Any(x => x.Word == "target" || x.Effect == CardEffect.Search)) { why = "results row: a chosen target or a search not implemented"; return null; } // 0.3.53
                    rows.Add(new DiceRow(r.GetProperty("min").GetInt32(), r.TryGetProperty("max", out var mxEl) && mxEl.TryGetInt32(out int mx) ? mx : null, rl.Value));
                }
                ae = ae with { Results = rows.ToImmutable() };
            }
            EffectCondition? cond = null;
            if (e.TryGetProperty("if", out var ifEl) && (cond = EffectConditionOf(ifEl)) == null) { why = $"{kind} effect list: '{node}' condition not implemented"; return null; }
            list.Add(ae with { Amount = amt, Optional = EffectFlag(e, "optional"), IfYouDid = EffectFlag(e, "ifYouDid"), IfYouDidNot = EffectFlag(e, "ifYouDidNot"), If = cond });
        }
        if (E8bLists.PaysTwice(effects)) { why = $"{kind} effect list with more than one payment not implemented"; return null; } // E8b
        if (E8bLists.WhenPaidUnpaid(effects)) { why = $"{kind} effect list: 'when you do' without a payment before it not implemented"; return null; } // E8b
        if (AttachCreated.Misplaced(effects)) { why = AttachCreated.Refused; return null; } // D105
        if (PlayFromExile.Unlinked(effects)) { why = $"{kind} effect list: a delayed ability without an exileTop before it not implemented"; return null; } // D99
        if (CastFree.Twice(effects)) { why = $"{kind} effect list: {CastFree.TwiceRefused}"; return null; } // D100
        if (E8bLists.UnboundChosen(effects, kind) is string ubc) { why = $"{kind} effect list: {ubc}"; return null; }
        // 0.3.51 (v0.35): several effects may name the spell's one target (the checker gates it by MINOR); at most one target word.
        if (list.Where(x => x.TargetsRequired > 0).Select(x => x.Word).Distinct().Count() > 1 || list.Count(x => x.Word == "target") > 1) { why = $"{kind} effect list with more than 1 targeted effect not implemented"; return null; }
        for (int i = 0; i < list.Count; i++) // 0.3.49: "that card" needs the exile just before it (the checker's blink shape)
            if (list[i].Word == ZoneReturnWords.MovedByPreviousEffect && (i == 0 || list[i - 1].Word != "targetCreatureYouControl" || list[i].Optional || list[i].IfYouDid || list[i].IfYouDidNot))
            { why = $"{kind} effect list: 'that card' needs the exile of target creatures you control just before it"; return null; }
        return list.ToImmutable();
    }

    /// <summary>0.3.51 (v0.35, E6b): a list effect's word: its reduced target word, "group" for a group that rides whole (the selector JSON in
    /// <paramref name="groupSel"/>), or "" (none).</summary>
    private static string ListWordOf(JsonElement e, string kind, out string? groupSel)
    {
        groupSel = null;
        string node = e.TryGetProperty("node", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString()! : "";
        if (node is "choose" or "lookTop" or "pay" or "reflexive" or "delayed") return "you"; // E8b: always the controller (608.2d)
        if (node == "search") return e.TryGetProperty("library", out var lb) && lb.ValueKind == JsonValueKind.String ? lb.GetString()! : ""; // 0.3.53
        if (!e.TryGetProperty("target", out var t)) return "";
        if (kind == "triggered" && V06Tables.TriggerListTargetNodes.Contains(node) && V06Tables.TriggerTargetSpecOf(t) != null) return "target"; // 0.3.53 (v0.36, E7a, D87)
        if (t.ValueKind == JsonValueKind.String) return t.GetString()!;
        if (kind == "spell" && DslVocabulary.SpellGroupNodes.Contains(node) && V06Tables.IsSpellGroupShape(t)) { groupSel = t.GetRawText(); return "group"; }
        if (kind == "triggered" && node == "destroy" && V06Tables.IsDestroyGroupShape(t)) { groupSel = t.GetRawText(); return "group"; } // E9b
        return "";
    }
    /// <summary>0.3.51 (v0.35, E6b): does a triggered list name the trigger object (an effect on it, or an amount or condition reading it)?
    /// Then the list node carries Word "triggerObject", so the trigger stamps the object it saw (I7), as a single triggered effect does.</summary>
    internal static bool ListUsesTriggerObject(ImmutableArray<AbilityEffect> list)
    {
        static bool R(ComputedAmount? a) => a is { Kind: "statOf", Ref: "triggerObject" };
        return list.Any(x => x.Word == "triggerObject" || R(x.Amount) || R(x.PowerAmount) || R(x.ToughnessAmount) || R(x.If?.Left) || R(x.If?.Right)
            || (x.Results is { } rows && rows.Any(r => ListUsesTriggerObject(r.Effects))));
    }
    /// <summary>0.3.51: a list's pump / grantKeyword duration: absent or untilEndOfTurn (514.2); anything else is not built (null).</summary>
    private static string? ListDuration(JsonElement e)
        => !e.TryGetProperty("duration", out var d) ? "untilEndOfTurn" : d.ValueKind == JsonValueKind.String && d.GetString() == "untilEndOfTurn" ? "untilEndOfTurn" : null;
    private static int PumpInt(JsonElement e, string f) => e.TryGetProperty(f, out var v) && v.TryGetInt32(out int n) ? n : 0;
    /// <summary>0.3.51 (v0.35, E6b): does this spell's effect list use an E6b shape (a v0.35 list shape or an effect `if`)? Such a spell is
    /// targeted by its `targets` word alone (CardDefinition.SpellTargetWord); older lists keep their first-effect targeting.</summary>
    /// <summary>TEST-ONLY (0.3.52, E6c): the 0.3.51 loader, which asked the single-effect path about a spell list that starts with scry.</summary>
    internal static bool TestE6cNoScrySpellList;
    private static bool UsesBatch6bListShape(JsonElement effects)
        => effects.EnumerateArray().Any(e => e.TryGetProperty("if", out _)
            || (e.TryGetProperty("node", out var n) && n.ValueKind == JsonValueKind.String
                && DslVocabulary.EffectListShapesSince.TryGetValue(n.GetString() + "." + ListWordOf(e, "spell", out _), out var since) && since == DslVocabulary.Batch6bSince));
    /// <summary>0.3.51 (v0.35, E6b; 608.2c): an effect's `if` (checked by the v0.6 checker): `is` of the target, or `compare`.</summary>
    internal static EffectCondition? EffectConditionOf(JsonElement c)
    {
        string? S(string f) => c.TryGetProperty(f, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        (ComputedAmount? A, int N) Amt(string f)
        {
            if (!c.TryGetProperty(f, out var v)) return (null, 0);
            if (v.ValueKind == JsonValueKind.Number) return (null, v.GetInt32());
            if (v.TryGetProperty("kind", out var k) && k.GetString() == "fixed") return (null, v.GetProperty("n").GetInt32());
            return (ComputedAmount.FromJson(v), 0);
        }
        switch (S("condition"))
        {
            case "is" when S("of") == "target" && c.TryGetProperty("selector", out var sel) && sel.ValueKind == JsonValueKind.Object:
                return new EffectCondition("is", Of: "target", Selector: sel.GetRawText());
            case "compare" when S("op") == "atLeast":
                {
                    var (l, ln) = Amt("left"); var (r, rn) = Amt("right");
                    return new EffectCondition("compare", Left: l, LeftN: ln, Op: "atLeast", Right: r, RightN: rn);
                }
            default: return null;
        }
    }

    /// <summary>0.3.21 (schema v0.16, walkthrough 2026-11-28 §6): one cost modifier, from a checked v0.16 body. `isStatic`: the ability
    /// kind (appliesTo + affected); otherwise the card's self `costModifier`. Every check here repeats a checker rule, so a card the
    /// checker accepted always parses (the grid would catch an over-promise).</summary>
    private static bool TryCostModifier(JsonElement a, bool isStatic, out CostModifierDef? def, out string why)
    {
        def = null; why = "";
        if (a.ValueKind != JsonValueKind.Object) { why = "costModifier must be an object"; return false; }
        string Str(string k) => a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        string dir = Str("direction"), turn = a.TryGetProperty("turn", out _) ? Str("turn") : "any";
        if (!DslVocabulary.CostModifierDirections.Contains(dir)) { why = $"costModifier direction '{dir}' not implemented"; return false; }
        if (!DslVocabulary.CostModifierTurns.Contains(turn)) { why = $"costModifier turn '{turn}' not implemented"; return false; }
        string applies = isStatic ? Str("appliesTo") : "self";
        if (isStatic && !DslVocabulary.CostModifierAppliesTo.Contains(applies)) { why = $"costModifier appliesTo '{applies}' not implemented"; return false; }
        if (!a.TryGetProperty("amount", out var am) || am.ValueKind != JsonValueKind.Object) { why = "costModifier needs an amount object"; return false; }
        // 0.3.22 (part 2): {mana}, {mana, per} (that amount per matching permanent), {totalManaValue} (generic, 202.3).
        var keys = am.EnumerateObject().Select(p => p.Name).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        bool fixedAmt = keys.SequenceEqual(new[] { "mana" }), perAmt = keys.SequenceEqual(new[] { "mana", "per" }), tmvAmt = keys.SequenceEqual(new[] { "totalManaValue" });
        if (!fixedAmt && !perAmt && !tmvAmt) { why = "costModifier amount must be {mana}, {mana, per} or {totalManaValue}"; return false; }
        ManaCost amt = ManaCost.Zero;
        if (!tmvAmt)
        {
            var mEl = am.GetProperty("mana");
            if (mEl.ValueKind != JsonValueKind.String) { why = "costModifier mana must be a string"; return false; }
            try { amt = ManaCost.Parse(mEl.GetString()!); } catch (FormatException) { why = $"costModifier mana '{mEl.GetString()}' unparseable"; return false; }
            if (amt.HasPhyrexian) { why = "Phyrexian mana symbol in a cost modifier not implemented (107.4f, O-45)"; return false; }
            if (dir == "reduce" && DslVocabulary.CostReductionGenericOnly && amt.Total != amt.Generic) { why = "coloured cost reduction not implemented"; return false; }
        }
        Selector? Counted(string k)
        {
            if (!am.TryGetProperty(k, out var e)) return null;
            if (k == "per" && !isStatic && E9aLists.IsGraveyardCount(e)) return Selectors.Parse(E9aLists.WithoutZone(e)); // E9a (601.2f)
            var sel = Selectors.Parse(e);
            return sel.Of == "permanent" && sel.AllRead && sel.Mode == null && !sel.Self && sel.Relation == null ? sel : throw new FormatException(k);
        }
        Selector? per, tmv;
        try { per = Counted("per"); tmv = Counted("totalManaValue"); }
        catch (FormatException fe) { why = $"costModifier {fe.Message} must count permanents (of permanent)"; return false; }
        Selector? aff = null, tgts = null;
        string? keyword = null;
        if (isStatic)
        {
            if (!a.TryGetProperty("affected", out var afEl)) { why = "costModifier needs affected"; return false; }
            aff = Selectors.Parse(afEl);
            string want = applies == "activated" ? "permanent" : "spell"; // activated: the ability's source (602.2b)
            if (aff.Of != want || !aff.AllRead) { why = $"costModifier affected must be a {want} selector"; return false; }
            if (a.TryGetProperty("keywordAbility", out _))
            {
                keyword = Str("keywordAbility");
                if (applies != "activated" || !DslVocabulary.CostModifierKeywords.Contains(keyword)) { why = $"costModifier keywordAbility '{keyword}' not implemented"; return false; }
            }
            if (a.TryGetProperty("targeting", out var tEl))
            {
                tgts = Selectors.Parse(tEl);
                if (!tgts.AllRead) { why = "costModifier targeting has unhandled fields"; return false; }
            }
        }
        def = new CostModifierDef(isStatic ? applies : "spell", dir, amt, aff, turn, per, tmv, keyword, tgts, !isStatic && a.TryGetProperty(Monarch.CostGate, out var gate) && gate.ValueKind == JsonValueKind.True);
        return true;
    }

    /// <summary>Clone shape: a creature carrying a spell body is only legal
    /// when the single effect is copyPermanent targeting a creature (CR 707:
    /// it enters as a copy). Every other off-spell spell body stays rejected.</summary>
    private static bool IsCloneShape(IReadOnlyList<string> types, JsonElement spEl)
    {
        // 0.3.33: exactly [Creature]; spellBodyNotOnArtifact/Enchantment/Land keep a spell body off every other set.
        if (types.Count != 1 || !types[0].Equals("Creature", StringComparison.OrdinalIgnoreCase)) return false;
        if (!spEl.TryGetProperty("targets", out var tEl) || tEl.ValueKind != JsonValueKind.String
            || tEl.GetString() != "targetCreature") return false;
        if (!spEl.TryGetProperty("effects", out var eEl) || eEl.ValueKind != JsonValueKind.Array
            || eEl.GetArrayLength() != 1) return false;
        var e0 = eEl[0];
        if (e0.ValueKind != JsonValueKind.Object) return false;
        if (!e0.TryGetProperty("node", out var nEl) || nEl.ValueKind != JsonValueKind.String
            || nEl.GetString() != "copyPermanent") return false;
        return e0.TryGetProperty("target", out var gEl) && gEl.ValueKind == JsonValueKind.String
            && gEl.GetString() == "targetCreature";
    }

    /// <summary>The first field in DslVocabulary.EnumStringFields whose value is
    /// neither a string nor null, or EnumStringArrayFields that is not an array
    /// of strings, anywhere in the card (document order; the test-only `expect`
    /// block is skipped). Null means absent, as for every optional field.</summary>
    private static string? NonStringEnumField(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in el.EnumerateObject())
            {
                if (p.Name == "expect") continue;
                if (p.Name == "abilities" && el.TryGetProperty("node", out _)) continue; // 0.3.27: a token's own v0.6 abilities, checked when the token parses
                if (p.Name == "target" && DescribedTargets.Marked(el)) continue; // D127: judged by its table
                if (p.Name == "target" && E8bLists.IsPutBack(el)) continue; // E8b: judged whole
                if (p.Name == "effects" && (V06Tables.IsCounterThenExileShape(p.Value) || AbilityShapes.Any(p.Value, mode: true))) continue; // E9b, E10: judged whole
                if (p.Name == "rider") continue; // D97: checked whole (manifest addMana, riderEffects)
                if (p.Name == "ability" && el.TryGetProperty("node", out var rfn) && rfn.ValueKind == JsonValueKind.String && rfn.GetString() is "reflexive" or "delayed") continue; // 0.3.42 (§10): checked whole by V06Tables.IsAttachThenReflexiveShape
                if (p.Name == "target" && p.Value.ValueKind == JsonValueKind.Object && el.TryGetProperty("node", out var gpn) && gpn.ValueKind == JsonValueKind.String
                    && ((gpn.GetString() == "pump" && V06Tables.IsGroupPumpShape(p.Value))
                        || (V06Tables.TriggerListTargetNodes.Contains(gpn.GetString()!) && V06Tables.TriggerTargetSpecOf(p.Value) != null) // 0.3.53 (v0.36, E7a): a trigger's chosen target rides whole
                        || (V06Tables.TriggerGroupNodes.ContainsKey(gpn.GetString()!) && V06Tables.IsGroupPumpShape(p.Value))
                        || (V06Tables.TriggerTargetAnyNodes.Contains(gpn.GetString()!) && V06Tables.IsTriggerTargetAnyShape(p.Value))
                        || (gpn.GetString() == "damage" && V06Tables.IsDamageEachShape(p.Value))
                        || (gpn.GetString() == "destroy" && V06Tables.IsDestroyGroupShape(p.Value)) // E9b
                        || (gpn.GetString() == "sacrifice" && V06Tables.IsPlayerSacrificeShape(p.Value)) // E9b
                        || (gpn.GetString() == "moveZone" && (V06Tables.IsDiedCardOfSubtype(p.Value) || V06Tables.IsExileHostTarget(p.Value))) // E9b
                        || (gpn.GetString() == "tap" && V06Tables.IsPerOpponentTargetShape(p.Value)) // E9b
                        || (gpn.GetString() == "removeKeyword" && V06Tables.IsSpellGroupShape(p.Value)) // batch 7b
                        || (DslVocabulary.SpellGroupNodes.Contains(gpn.GetString()!) && V06Tables.IsSpellGroupShape(p.Value)) // 0.3.51 (v0.35): a spell's group rides whole
                        || (gpn.GetString() == "destroy" && V06Tables.IsRandomShape(p.Value))
                        || (gpn.GetString() == "castFromGraveyard" && V06Tables.IsGraveyardCardTargetShape(p.Value))
                        || (gpn.GetString() == "moveZone" && (V06Tables.IsGraveyardCardTargetShapeV33(p.Value) || V06Tables.IsExileUntilTargetShape(p.Value))) // 0.3.49 (v0.33): a zone return's chosen target rides whole
                        || (V06Tables.ChosenObjectNodes.ContainsKey(gpn.GetString()!) && V06Tables.IsChosenShape(p.Value)))) continue; // 0.3.48: a chosen-objects selector rides whole // 0.3.36: a triggered group pump rides whole (Nagao); 0.3.37: a group or chosen target of addCounters/damage; 0.3.38: damage to each [selector], destroy at random; 0.3.42: castFromGraveyard's graveyard card
                var v = p.Value;
                if (DslVocabulary.EnumStringFieldSet.Contains(p.Name))
                {
                    if (v.ValueKind != JsonValueKind.String && v.ValueKind != JsonValueKind.Null)
                        return $"{p.Name} must be a string (got {v.ValueKind})";
                    continue;
                }
                if (DslVocabulary.EnumStringArrayFieldSet.Contains(p.Name))
                {
                    if (v.ValueKind == JsonValueKind.Null) continue;
                    if (v.ValueKind != JsonValueKind.Array)
                        return $"{p.Name} must be an array of strings (got {v.ValueKind})";
                    int i = 0;
                    foreach (var e in v.EnumerateArray())
                    {
                        if (e.ValueKind != JsonValueKind.String
                            && !(e.ValueKind == JsonValueKind.Object && e.TryGetProperty("chosen", out _) && p.Name is "subtypes" or "anySubtypes" or "colors" or "anyColors")) // 0.3.38 (§2.6): checked by the v0.6 selector validator
                            return $"{p.Name} must be an array of strings (got {e.ValueKind} at [{i}])";
                        i++;
                    }
                    continue;
                }
                string? inner = NonStringEnumField(v);
                if (inner != null) return inner;
            }
        }
        else if (el.ValueKind == JsonValueKind.Array)
            foreach (var e in el.EnumerateArray())
            {
                string? inner = NonStringEnumField(e);
                if (inner != null) return inner;
            }
        return null;
    }

    private static List<string> StrList(JsonElement c, string prop)
    {
        var out_ = new List<string>();
        if (c.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Array)
            foreach (var e in el.EnumerateArray())
                if (e.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(e.GetString()))
                    out_.Add(e.GetString()!.Trim());
        return out_;
    }

    private static int? IntProp(JsonElement c, string prop)
        => c.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : null;

    /// <summary>0.3.2: the pre-B2 land mana shape ({T}: add one mana of one color, nothing else, on a Land) keeps loading as
    /// `Produces` (ActivateManaAbility, unchanged logs). Every other addMana ability is a generic activated ability.</summary>
    private static bool IsLegacyLandMana(JsonElement a, List<string> types)
    {
        if (!types.Contains("Land")) return false;
        foreach (var k in new[] { "timing", "limit", "zone", "activateIf", "activateIfV06" }) if (a.TryGetProperty(k, out _)) return false; // 0.3.38: activateIfV06 too (a conditioned mana ability is never the plain land shape)
        if (!a.TryGetProperty("effects", out var ef) || ef.ValueKind != JsonValueKind.Array || ef.GetArrayLength() != 1) return false;
        var e = ef[0];
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("node", out var n) || n.ValueKind != JsonValueKind.String || n.GetString() != "addMana") return false;
        if (e.TryGetProperty("orColors", out _)) return false;
        foreach (var k in new[] { "spendOnly", "rider", "couldProduce", "combinations" }) if (e.TryGetProperty(k, out _)) return false; // 0.3.38
        // amount 1 is the one-mana default (every pre-0.7 corpus file writes it; the pre-0.6 parser never read it).
        if (e.TryGetProperty("amount", out var am) && !(am.ValueKind == JsonValueKind.Number && am.TryGetInt32(out int an) && an == 1)) return false;
        return a.TryGetProperty("costs", out var cs) && cs.ValueKind == JsonValueKind.Array && cs.GetArrayLength() == 1
            && cs[0].ValueKind == JsonValueKind.Object && cs[0].TryGetProperty("cost", out var c0) && c0.ValueKind == JsonValueKind.String && c0.GetString() == "tap";
    }

    internal static ManaColor? ColorOf(string c) => c switch
    {
        "W" => ManaColor.White, "U" => ManaColor.Blue, "B" => ManaColor.Black, "R" => ManaColor.Red, "G" => ManaColor.Green, "C" => ManaColor.Colorless,
        _ => null,
    };

    /// <summary>0.3.2: one effect of an activated ability. One-shot nodes go through the spell triple table (same shapes and
    /// resolution as the one-effect spell); addMana, pump, grantKeyword and gainControl are parsed here.</summary>
    private static AbilityEffect? TryAbilityEffect(JsonElement e, string cardId, string oracleId, List<CardDefinition> extra, out string? why, bool v06Words = false)
    {
        if (v06Words && DescribedTargets.Marked(e)) return DescribedTargets.Lower(e, out why) is { } said ? said[0] : null; // D127
        if (v06Words && E8bLists.IsPutBack(e)) { why = null; return new AbilityEffect(CardEffect.PutBackOnTop, e.GetProperty("count").GetInt32(), 0, "", "you", null, "you"); } // E8b (401.4)
        why = null;
        string? Str0(string f) => e.TryGetProperty(f, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        string node = e.TryGetProperty("node", out var nEl) && nEl.ValueKind == JsonValueKind.String ? nEl.GetString()! : "";
        // AE: attach names its chosen target `to` (702.6a); its attachment is its own source ("self", the only reduced word).
        string word = e.TryGetProperty(node == "attach" ? "to" : "target", out var tEl) && tEl.ValueKind == JsonValueKind.String ? tEl.GetString()! : "";
        if (node == "search") // I (v0.15): Arid Mesa; never a mana ability (605.1a)
        {
            if (!v06Words) { why = "activated effect 'search' needs a v0.15 file"; return null; }
            if (!TrySearchSpec(e, out var asp, out var asw)) { why = asw; return null; }
            return new AbilityEffect(CardEffect.Search, 0, 0, "", "you", null, "", Search: asp);
        }
        if (v06Words && node == "moveZone") // 0.3.49 (v0.33, D84): a card from your graveyard (chosen target, or this card) to your hand or the battlefield
        {
            Zone? az = Str0("destination") switch { "battlefield" => Zone.Battlefield, "hand" => Zone.Hand, _ => null };
            if (az == null) { why = "activated zone return: destination not implemented"; return null; }
            if (e.TryGetProperty("target", out var agEl) && agEl.ValueKind == JsonValueKind.Object && V06Tables.IsGraveyardCardTargetShapeV33(agEl))
            {
                var asel = new System.Text.Json.Nodes.JsonObject();
                foreach (var p in agEl.EnumerateObject()) if (p.Name != "zone") asel[p.Name] = System.Text.Json.Nodes.JsonNode.Parse(p.Value.GetRawText());
                return new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "card", null, null, ZoneReturnWords.GraveyardCard, TargetQuality: asel.ToJsonString(), Destination: az);
            }
            bool selfT = word == "self" || (e.TryGetProperty("target", out var asEl) && asEl.ValueKind == JsonValueKind.Object && asEl.TryGetProperty("self", out var asv) && asv.ValueKind == JsonValueKind.True);
            if (selfT && az == Zone.Hand) return new AbilityEffect(CardEffect.MoveZoneTo, 0, 0, "", null, null, ZoneReturnWords.SelfFromGraveyard, Destination: az);
            why = "activated effect 'moveZone' with this target not implemented"; return null;
        }
        if (v06Words && node == CastFree.Node) return CastFree.Of(e, ComputedOfAny(e), out why); // D100 (608.2g)
        if (v06Words && node == "exileTop") // D99 (701.18b): your library
        {
            int top = e.TryGetProperty("count", out var tcEl) && tcEl.TryGetInt32(out int tc) ? tc : 0;
            if (top < 1 && ComputedOfAny(e) == null) { why = "exileTop needs count >= 1"; return null; }
            return new AbilityEffect(CardEffect.ExileTop, top, 0, "", "you", null, e.TryGetProperty("play", out var plEl) && plEl.ValueKind == JsonValueKind.String ? plEl.GetString()! : "", Amount: ComputedOfAny(e));
        }
        if (v06Words && node == "proliferate") return new AbilityEffect(CardEffect.Proliferate, 0, 0, "", null, null, ""); // E9b (701.34a): no target
        if (v06Words && node == "removeKeyword") // batch 7b (113.10b, 611.2c): "[group] lose [keywords] until end of turn"
        {
            if (!e.TryGetProperty("target", out var rkT) || !V06Tables.IsSpellGroupShape(rkT)) { why = "removeKeyword with this target not implemented"; return null; }
            var rk = GrantedKeywordsOf(e);
            if (rk is not { Count: > 0 } || rk.Any(x => !DslVocabulary.GrantableKeywords.Contains(x))) { why = "removeKeyword needs known keywords"; return null; }
            return new AbilityEffect(CardEffect.RemoveKeyword, 0, 0, "", null, null, "group", Keyword: rk[0], Keywords: rk.ToImmutableArray(),
                Duration: Str0("duration") ?? "untilEndOfTurn", GroupSelector: rkT.GetRawText());
        }
        if (v06Words && node is "damage" or "destroy" && GroupTargetOf(e, word) is string gsel) // 0.3.38 (v0.27, §5): each / random
        {
            using var gd = JsonDocument.Parse(gsel);
            if (node == "damage" && V06Tables.IsDamageEachShape(gd.RootElement))
            {
                int gamt = e.TryGetProperty("amount", out var gaEl) && gaEl.TryGetInt32(out int gan) ? gan : 0;
                if (gamt < 1 && ComputedOf(e, "amount") == null) { why = "damage needs amount >= 1"; return null; }
                return new AbilityEffect(CardEffect.DamageAny, gamt, 0, "", null, null, "group", GroupSelector: gsel);
            }
            if (node == "destroy" && V06Tables.IsRandomShape(gd.RootElement))
                return new AbilityEffect(CardEffect.DestroyTargetCreature, 0, 0, "", null, null, "random", GroupSelector: gsel);
            why = $"activated effect '{node}' with this target not implemented"; return null;
        }
        if (v06Words && node == "addCounters" && e.TryGetProperty("target", out var acEl) && acEl.ValueKind == JsonValueKind.Object && V06Tables.IsGroupPumpShape(acEl))
        { // 0.3.53 (v0.36, E7a; 122.1, 608.2f): "put a +1/+1 counter on each creature you control" (Abandoned Air Temple)
            int acn = e.TryGetProperty("count", out var acc) && acc.TryGetInt32(out int acv) ? acv : 0;
            if (acn < 1 && ComputedOf(e, "count") == null) { why = "addCounters needs count >= 1"; return null; }
            if (Str0("kind") != "p1p1") { why = $"activated addCounters kind '{Str0("kind")}' not implemented"; return null; }
            return new AbilityEffect(CardEffect.AddCounters, acn, 0, "", null, "p1p1", "group", GroupSelector: acEl.GetRawText());
        }
        // 0.3.53 (v0.36, E7a; 115.1c): "another target creature you control": the reduced word targetCreature plus the rest of the selector,
        // ANDed by the target check (CardDefinition.TargetQuality).
        string? quality0 = v06Words && word == "targetCreature" && V06Tables.QualifiedTargetNodes.Contains(node) ? Str0("targetQuality") : null;
        if (!DslVocabulary.ActivatedTargets.TryGetValue(node, out var words) || !words.Contains(word)
            || (!v06Words && node is "attach" or "rollDice" or "destroy" or "createToken"))
        { why = $"activated effect '{node}' with target '{word}' not implemented"; return null; }
        int Int(string f, int dflt) => e.TryGetProperty(f, out var v) && v.TryGetInt32(out int n) ? n : dflt;
        string? Str(string f) => e.TryGetProperty(f, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        bool targeted = word.StartsWith("target", StringComparison.Ordinal);
        string ttype = word switch { "targetCreature" => "creature", "targetAny" => "any", "targetPlayer" => "player", "targetOpponent" => "opponent", _ => "" };
        switch (node)
        {
            case "createToken": // 0.3.53 (v0.36, E7a; 111.1, 111.2, 602.2b)
                {
                    if (!TryTokenDef(e, cardId, oracleId, extra, out string? ctid, out string? cterr)) { why = cterr; return null; }
                    int ctn = Int("count", 1);
                    if (ctn < 1) { why = "createToken needs count >= 1"; return null; }
                    return new AbilityEffect(CardEffect.CreateToken, ctn, 0, "", "you", null, word, TokenId: ctid,
                        Tapped: e.TryGetProperty("tapped", out var ctp) && ctp.ValueKind == JsonValueKind.True);
                }
            case "attach":
                {
                    string att = e.TryGetProperty("attachment", out var atEl) && atEl.ValueKind == JsonValueKind.String ? atEl.GetString()! : "";
                    if (att != "self") { why = $"attach with attachment '{att}' not implemented"; return null; }
                    // 0.3.36 (702.6c): an equip quality (v0.25), ANDed with the word's selector by the target check.
                    string? quality = v06Words && e.TryGetProperty("targetQuality", out var tqEl) && tqEl.ValueKind == JsonValueKind.String ? tqEl.GetString() : null;
                    return new AbilityEffect(CardEffect.Attach, 0, 1, "creature", null, null, word, TargetQuality: quality); // "you control": the selector (SpellTargetSelector)
                }
            case "addMana":
                {
                    // 0.3.38 (v0.27, §3): strings attached, could produce, combinations. Selectors ride as JSON (read through the
                    // characteristics view when used, I21).
                    string? Raw(string f, string? sub = null) => e.TryGetProperty(f, out var o) && o.ValueKind == JsonValueKind.Object
                        ? (sub == null ? o.GetRawText() : o.TryGetProperty(sub, out var so) && so.ValueKind == JsonValueKind.Object ? so.GetRawText() : null) : null;
                    string? spendOnly = Raw("spendOnly", "cast"), orActivate = Raw("spendOnly", "activate"), riderOn = Raw("rider", "spentOn"), could = Raw("couldProduce");
                    string? riderKw = e.TryGetProperty("rider", out var rdEl) && rdEl.ValueKind == JsonValueKind.Object && rdEl.TryGetProperty("grantKeyword", out var gkEl) && gkEl.ValueKind == JsonValueKind.String ? gkEl.GetString() : null;
                    var riderDoes = RiderEffects.Of(e);
                    if (riderOn != null && riderKw == null && riderDoes == null) { why = "addMana rider needs grantKeyword or effects"; return null; }
                    ImmutableArray<ImmutableArray<ManaColor>>? combos = null;
                    if (e.TryGetProperty("combinations", out var cbEl) && cbEl.ValueKind == JsonValueKind.Array)
                    {
                        var all = ImmutableArray.CreateBuilder<ImmutableArray<ManaColor>>();
                        foreach (var cb in cbEl.EnumerateArray())
                        {
                            var one = ImmutableArray.CreateBuilder<ManaColor>();
                            foreach (var x in cb.EnumerateArray())
                            {
                                var cx = x.ValueKind == JsonValueKind.String ? ColorOf(x.GetString()!) : null;
                                if (cx == null) { why = "addMana combinations holds an unknown color"; return null; }
                                one.Add(cx.Value);
                            }
                            if (one.Count == 0) { why = "addMana combinations holds an empty entry"; return null; }
                            all.Add(one.ToImmutable());
                        }
                        if (all.Count == 0) { why = "addMana combinations is empty"; return null; }
                        combos = all.ToImmutable();
                    }
                    if (could != null || combos != null)
                    {
                        if (could != null && combos != null) { why = "addMana takes couldProduce or combinations, not both"; return null; }
                        if (Str("color") != null || e.TryGetProperty("orColors", out _)) { why = "addMana couldProduce/combinations replace color"; return null; }
                        if (could != null && Int("amount", 1) != 1) { why = "addMana couldProduce with amount other than 1 not implemented"; return null; }
                        return new AbilityEffect(CardEffect.AddMana, combos?[0].Length ?? 1, 0, "", "you", null, word,
                            SpendOnlyCast: spendOnly, RiderSpentOn: riderOn, RiderKeyword: riderKw, RiderEffect: riderDoes, CouldProduce: could, Combinations: combos) { SpendOnlyActivate = orActivate };
                    }
                    var col = ColorOf(Str("color") ?? "");
                    if (col == null) { why = $"addMana color '{Str("color")}' unknown"; return null; }
                    ManaColor[]? choice = null;
                    if (e.TryGetProperty("orColors", out var oc) && oc.ValueKind == JsonValueKind.Array)
                    {
                        var l = new List<ManaColor> { col.Value };
                        foreach (var x in oc.EnumerateArray())
                        {
                            var cx = x.ValueKind == JsonValueKind.String ? ColorOf(x.GetString()!) : null;
                            if (cx == null) { why = "addMana orColors holds an unknown color"; return null; }
                            if (!l.Contains(cx.Value)) l.Add(cx.Value);
                        }
                        if (l.Count > 1) choice = l.ToArray();
                    }
                    int amount = Int("amount", 1);
                    if (amount < 1) { why = "addMana amount must be >= 1"; return null; }
                    return new AbilityEffect(CardEffect.AddMana, amount, 0, "", "you", null, word, Color: choice == null ? col : null, Choice: choice.ToImmutableOrNull(),
                        SpendOnlyCast: spendOnly, RiderSpentOn: riderOn, RiderKeyword: riderKw, RiderEffect: riderDoes) { SpendOnlyActivate = orActivate };
                }
            case "addManaIdentity":
                // D1 (INT-7; CR 903.4, 903.4f): the colors are read at resolution from the activator's commander(s).
                return new AbilityEffect(CardEffect.AddMana, 1, 0, "", "you", null, word, FromCommanderIdentity: true)
                { RiderSpentOn = RiderEffects.SpentOn(e), RiderKeyword = RiderEffects.Keyword(e), RiderEffect = RiderEffects.Of(e) }; // D97
            case "rollDice": // 0.3.30 (v0.23, 706): "roll N dS" — count (default 1) dice of `sides` sides, one instruction
                {
                    int sides = Int("sides", 0), dcount = Int("count", 1);
                    if (sides < 2) { why = "rollDice needs sides >= 2"; return null; }
                    if (dcount < 1) { why = "rollDice needs count >= 1"; return null; }
                    return new AbilityEffect(CardEffect.RollDice, dcount, 0, "", "you", null, word, Sides: sides);
                }
            case "pump":
                return new AbilityEffect(CardEffect.Pump, 0, targeted ? 1 : 0, ttype, null, null, word,
                    Power: Int("power", 0), Toughness: Int("toughness", 0), Duration: Str("duration") ?? "untilEndOfTurn", TargetQuality: quality0);
            case "grantKeyword":
                {
                    if (e.TryGetProperty("keywords", out _)) { why = "activated grantKeyword 'keywords' not implemented (one keyword per effect)"; return null; }
                    string kw = (Str("keyword") ?? "").ToLowerInvariant();
                    if (!DslVocabulary.GrantableKeywords.Contains(kw)) { why = $"grantKeyword keyword '{kw}' unknown"; return null; }
                    return new AbilityEffect(CardEffect.GrantKeyword, 0, targeted ? 1 : 0, ttype, null, null, word, Keyword: kw, Duration: Str("duration") ?? "untilEndOfTurn", TargetQuality: quality0);
                }
            case "gainControl":
                return new AbilityEffect(CardEffect.GainControl, 0, targeted ? 1 : 0, ttype, null, null, word, Duration: Str("duration") ?? "untilEndOfTurn");
            case "preventDamage": // 0.3.42 (v0.28, D76, 615.7): "prevent the next N damage that would be dealt to ~ this turn"
                {
                    if (!v06Words) { why = "activated effect 'preventDamage' needs a v0.28 file"; return null; }
                    int n = Int("amount", 0);
                    if (n < 1) { why = "activated preventDamage needs integer 'amount' >= 1"; return null; }
                    return new AbilityEffect(CardEffect.PreventDamageShield, n, 0, "", null, null, word);
                }
            case "chooseSource": // 0.3.42 (v0.28, D76, 609.7a): Opal-Eye's "the next time a source of your choice would deal damage"
                if (!v06Words) { why = "activated effect 'chooseSource' needs a v0.28 file"; return null; }
                return new AbilityEffect(CardEffect.RedirectNextDamage, 0, 0, "", null, null, word);
            case "tap": // 0.3.36 (v0.25, 701.26a)
                if (!v06Words) { why = "activated effect 'tap' needs a v0.25 file"; return null; }
                return new AbilityEffect(CardEffect.TapTarget, 0, 1, "creature", null, null, word, TargetQuality: quality0);
        }
        if (!TrySpellEffect(e, DslVocabulary.ActivatedSpellTargets(node, word), true, cardId, oracleId, extra,
            out CardEffect eff, out int val, out int treq, out string sttype, out string? tplayer, out _, out string? ckind,
            out _, out _, out _, out _, out _, out _, out string? ewhy)) { why = ewhy; return null; }
        // 0.3.42 (v0.28, §7): "target attacking or blocking creature": the reduced word plus its state, ANDed by the target check.
        string? cq = v06Words && node == "damage" && word == "targetCreature" && e.TryGetProperty("targetQuality", out var cqEl) && cqEl.ValueKind == JsonValueKind.String ? cqEl.GetString() : null;
        return new AbilityEffect(eff, val, treq, sttype, tplayer, ckind, word, TargetQuality: cq ?? quality0);
    }

    /// <summary>0.3.38 (v0.27, §5): an effect's `target` that is a `mode: each` set or a `mode: random` pick, as selector JSON: the
    /// object the reducer let ride whole, or the alias word eachCreatureOpponentsControl (ruling 41a321a Q6) as its shorthand.</summary>
    internal static string? GroupTargetOf(JsonElement e, string word)
    {
        if (e.TryGetProperty("target", out var t) && t.ValueKind == JsonValueKind.Object
            && (V06Tables.IsDamageEachShape(t) || V06Tables.IsRandomShape(t))) return t.GetRawText();
        return word is DslVocabulary.EachCreatureOpponentsControl or "eachCreature" ? V06Tables.Default.Shorthands["target"][word] : null;
    }

    /// <summary>0.3.1 (slice B1): a non-mana activated ability. Costs: each kind at most once; sacrifice/discard selectors are
    /// {self:true} only (objectScope). The one effect is parsed as the one-effect spell with the same (node, word) triple.</summary>
    private static ActivatedDef? TryActivated(JsonElement a, int index, string cardId, string oracleId, List<CardDefinition> extra, out string? why, bool v06Words = false)
    {
        why = null;
        if (!a.TryGetProperty("costs", out var costs) || costs.ValueKind != JsonValueKind.Array || costs.GetArrayLength() == 0)
        { why = "activated ability needs a non-empty cost list"; return null; }
        var k = new AbilityCosts();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var co in costs.EnumerateArray())
        {
            string ck = co.ValueKind == JsonValueKind.Object && co.TryGetProperty("cost", out var ckEl) && ckEl.ValueKind == JsonValueKind.String ? ckEl.GetString()! : "";
            if (!DslVocabulary.ActivatedCostKinds.Contains(ck)) { why = $"activated ability cost '{ck}' not implemented"; return null; }
            if (!seen.Add(ck)) { why = $"activated ability cost '{ck}' listed twice not implemented"; return null; }
            bool self = co.TryGetProperty("selector", out var sel) && sel.ValueKind == JsonValueKind.Object
                && sel.TryGetProperty("self", out var sv) && sv.ValueKind == JsonValueKind.True;
            int Int(string f, int dflt) => co.TryGetProperty(f, out var v) && v.TryGetInt32(out int n) ? n : dflt;
            switch (ck)
            {
                case "mana":
                    string amt = co.TryGetProperty("amount", out var am) && am.ValueKind == JsonValueKind.String ? am.GetString()! : "";
                    try { k = k with { Mana = ManaCost.Parse(amt, allowX: v06Words) }; } catch (FormatException) { why = $"mana cost '{amt}' unparseable"; return null; }
                    if (k.Mana.HasPhyrexian) { why = $"Phyrexian mana symbol in an activation cost not implemented (107.4f, O-45)"; return null; }
                    break;
                case "tap": k = k with { Tap = true }; break;
                case "untap": k = k with { Untap = true }; break;
                case "exert": k = k with { Exert = true }; break; // E10 (701.43a)
                case LibraryDepth.ExileCost: // D109
                    if (!self || !v06Words) { why = "an exile cost of anything but this permanent not implemented"; return null; }
                    k = k with { ExileSelf = true }; break;
                case Planeswalkers.CostKind: // D107 (606.4): its card and its ability are judged by Planeswalkers.Refusal
                    if (!v06Words || !co.TryGetProperty("amount", out var ly) || !ly.TryGetInt32(out int change)) { why = "a loyalty cost needs a whole number 'amount'"; return null; }
                    k = k with { Loyalty = change }; break;
                case "sacrifice":
                    if (!self && v06Words && co.TryGetProperty("selector", out var scEl) && V06Tables.IsSacrificeChosenShape(scEl))
                    { k = k with { SacrificeSelector = scEl.GetRawText(), SacrificeCount = Int("count", 1) }; break; } // 0.3.49 (v0.33, D84): "sacrifice a land"
                    if (!self) { why = "sacrifice cost of another permanent not implemented"; return null; }
                    k = k with { SacrificeSelf = true }; break;
                case "discard":
                    if (self) k = k with { DiscardSelf = true };
                    else if (co.TryGetProperty("selector", out _)) { why = "discard cost selector other than self not implemented"; return null; }
                    else k = k with { DiscardCount = Int("count", 1) };
                    break;
                case "payLife": k = k with { PayLife = Int("amount", 0) }; break;
                case "removeCounters":
                    string kind = co.TryGetProperty("kind", out var kd) && kd.ValueKind == JsonValueKind.String ? kd.GetString()! : "";
                    if (v06Words && co.TryGetProperty("count", out var cx) && XAmounts.IsPlainX(cx) && (kind == "p1p1" || NamedCounters.IsNamed(kind))) { k = k with { RemoveXKind = kind }; break; } // D102 (107.3a)
                    if (v06Words && NamedCounters.IsNamed(kind)) // batch 7b
                    {
                        if (Int("count", 0) < 1) { why = "removeCounters needs count >= 1"; return null; }
                        k = k with { RemoveNamed = new NamedCounter(kind, Int("count", 0)) }; break;
                    }
                    if (kind != "p1p1") { why = $"removeCounters kind '{kind}' not implemented"; return null; }
                    k = k with { RemoveP1P1 = Int("count", 0) }; break;
            }
        }
        if (k.PayLife < 0 || k.RemoveP1P1 < 0 || k.DiscardCount < 0) { why = "negative cost amount"; return null; }
        int maxEff = DslVocabulary.EffectsFor("activated");
        if (!a.TryGetProperty("effects", out var ef) || ef.ValueKind != JsonValueKind.Array || ef.GetArrayLength() < 1 || ef.GetArrayLength() > maxEff && !(v06Words && AbilityShapes.Of("activated", ef) != null)) // D106: a listed shape may be longer
        { why = $"activated ability needs 1 to {maxEff} effects"; return null; }
        var effs = new List<AbilityEffect>();
        var whole = v06Words ? AbilityShapes.Of("activated", ef) : null; // E10: judged and lowered whole
        if (whole != null) effs.AddRange(AbilityShapes.Lower(whole, ef));
        else foreach (var e in ef.EnumerateArray())
        {
            var ae = TryAbilityEffect(e, cardId, oracleId, extra, out string? ewhy, v06Words);
            if (ae == null) { why = ewhy; return null; }
            // 0.3.25 (v0.18): computed amounts ride the reduced effect (`computedAmounts`); pump's +X/+Y, or the one amount slot.
            ae = ae.Effect == CardEffect.Pump ? ae with { PowerAmount = ComputedOf(e, "power"), ToughnessAmount = ComputedOf(e, "toughness") }
                : ae with { Amount = ComputedOfAny(e) };
            ae = ae with { Optional = EffectFlag(e, "optional"), IfYouDid = EffectFlag(e, "ifYouDid"), IfYouDidNot = EffectFlag(e, "ifYouDidNot") }; // 0.3.29 (v0.22): "you may", "if you do"
            effs.Add(ae);
        }
        if (whole?.SharesTarget != true && effs.Count(x => x.TargetsRequired > 0) > DslVocabulary.ActivatedMaxTargetedEffects) // D106: its effects are about one target
        { why = $"an activated ability with more than {DslVocabulary.ActivatedMaxTargetedEffects} targeted effect not implemented"; return null; }
        string Str(string f, string dflt) => a.TryGetProperty(f, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : dflt;
        string timing = Str("timing", "instant"), zone = Str("zone", "battlefield");
        if (timing is not ("instant" or "sorcery")) { why = $"timing '{timing}' not implemented"; return null; }
        if (zone is not ("battlefield" or "hand" or "graveyard") || (zone == "graveyard" && !v06Words)) { why = $"zone '{zone}' not implemented"; return null; }
        // 0.3.49 (v0.33, D84; 113.6, 602.2): an ability that works from the graveyard returns that card only (the checker's shape).
        if (zone == "graveyard" && (effs.Count != 1 || effs[0].Word != ZoneReturnWords.SelfFromGraveyard || k.Tap || k.Untap || k.SacrificeSelf || k.RemoveP1P1 > 0 || k.RemoveNamed != null || k.RemoveXKind != null || k.DiscardSelf))
        { why = "an ability from the graveyard: only \"return this card to your hand\" is implemented"; return null; }
        if (zone != "graveyard" && effs.Any(x => x.Word == ZoneReturnWords.SelfFromGraveyard)) { why = "return this card from your graveyard: needs an ability that works from the graveyard"; return null; }
        bool once = Str("limit", "") == "oncePerTurn";
        // 0.3.22 (v0.17, W4): the ability's own cost modifier ("this ability costs {1} less ... for each ..."); the reduced keyword
        // expansion names its keyword (DslV06 Reduce) so an equip-only modifier can tell an equip ability (702.6) from another attach.
        CostModifierDef? selfCm = null;
        if (a.TryGetProperty("costModifier", out var acm) && !TryCostModifier(acm, false, out selfCm, out string acmWhy)) { why = acmWhy; return null; }
        string? keywordOf = a.TryGetProperty("expandedFrom", out var kwf) && kwf.ValueKind == JsonValueKind.String ? kwf.GetString() : null;
        if (a.TryGetProperty("limit", out var lim) && !once) { why = $"limit '{lim}' not implemented"; return null; }
        string? ifDef = null; bool ifCmd = false;
        if (a.TryGetProperty("activateIf", out var ai) && ai.ValueKind == JsonValueKind.Object)
        {
            string cond = ai.TryGetProperty("condition", out var cEl) && cEl.ValueKind == JsonValueKind.String ? cEl.GetString()! : "";
            if (cond == "controlsCommander") ifCmd = true;
            else if (cond == "controls" && ai.TryGetProperty("permanent", out var pEl) && pEl.ValueKind == JsonValueKind.String) ifDef = pEl.GetString();
            else { why = $"activateIf condition '{cond}' not implemented"; return null; }
        }
        string? ifV06 = a.TryGetProperty("activateIfV06", out var aiv) && aiv.ValueKind == JsonValueKind.String ? aiv.GetString() : null; // 0.3.38
        // 605.1a: no target, could add mana, not loyalty, and (2026-11-06) its cost and effect move no card to or from a library.
        bool libraryMove = effs.Any(x => DslVocabulary.EffectMovesLibraryCard(x.Effect)); // 0.3.41 (O-39, F1): the table, not draw alone
        bool isMana = k.Loyalty == null && effs.Any(x => x.Effect == CardEffect.AddMana) && effs.All(x => x.TargetsRequired == 0) && !libraryMove;
        if (k.SacrificeCount != 1 && (k.SacrificeCount < 1 || k with { SacrificeSelector = null, SacrificeCount = 1 } != new AbilityCosts())) { why = "a cost that sacrifices several permanents is implemented as the ability's only cost"; return null; } // E8a row 5
        if (isMana && k.SacrificeSelector != null) { why = "a mana ability with a sacrifice cost of another permanent not implemented"; return null; } // 0.3.49 (D84)
        return new ActivatedDef(index, k, timing, once, zone, effs, isMana, ifDef, ifCmd, string.Join(", ", effs.Select(x => $"{x.Effect} {x.Word}")),
            keywordOf, selfCm, IfCondV06: ifV06);
    }

    private static bool TryLandMana(JsonElement a, out ManaColor color, out string why)
    {
        color = ManaColor.Colorless; why = "";
        if (!a.TryGetProperty("costs", out var costs) || costs.ValueKind != JsonValueKind.Array
            || costs.GetArrayLength() != 1)
        { why = "activated ability costs other than [tap] not implemented in Phase 2"; return false; }
        var co = costs[0];
        string ck = co.TryGetProperty("cost", out var ckEl) && ckEl.ValueKind == JsonValueKind.String ? ckEl.GetString()! : "";
        if (!DslVocabulary.CostSet.Contains(ck))
        { why = $"activated ability cost '{ck}' unknown (costs: {string.Join(", ", DslVocabulary.Costs)})"; return false; }
        if (!DslVocabulary.ActivatedShapes.Any(x => x.Cost == ck))
        { why = "activated ability costs other than [tap] not implemented in Phase 2"; return false; }
        if (!a.TryGetProperty("effects", out var ef) || ef.ValueKind != JsonValueKind.Array
            || ef.GetArrayLength() != 1)
        { why = "activated ability needs exactly 1 effect in Phase 2"; return false; }
        var e = ef[0];
        string? anode = e.TryGetProperty("node", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
        if (anode == null || !DslVocabulary.DefinedEffectNodeSet.Contains(anode))
        { why = $"activated ability effect node '{anode ?? "?"}' unknown"; return false; }
        if (!DslVocabulary.ActivatedEffectNodeSet.Contains(anode))
        { why = $"activated ability effect node '{anode}' not implemented in Phase 2"; return false; }
        string col = e.TryGetProperty("color", out var cEl) ? cEl.GetString() ?? "" : "";
        if (col != "W" && col != "U" && col != "B" && col != "R" && col != "G" && col != "C")
        { why = $"addMana color '{col}' unknown"; return false; }
        color = col switch
        {
            "W" => ManaColor.White,
            "U" => ManaColor.Blue,
            "B" => ManaColor.Black,
            "R" => ManaColor.Red,
            "G" => ManaColor.Green,
            _ => ManaColor.Colorless,
        };
        string tgt = e.TryGetProperty("target", out var tEl) ? tEl.GetString() ?? "" : "";
        if (!DslVocabulary.ActivatedShapes.Any(x => x.Cost == "tap" && x.Node == anode && x.Target == tgt))
        { why = $"addMana target '{tgt}' not implemented in Phase 2"; return false; }
        return true;
    }

    private static TriggerDef? TryTrigger(JsonElement a, out string? why, bool v06Words = false, string cardId = "", string oracleId = "", List<CardDefinition>? extra = null)
    {
        why = null;
        if (!a.TryGetProperty("trigger", out var tr) || tr.ValueKind != JsonValueKind.Object)
        { why = "triggered ability missing trigger"; return null; }
        string on = tr.TryGetProperty("on", out var onEl) && onEl.ValueKind == JsonValueKind.String ? onEl.GetString()! : "";
        if (!DslVocabulary.TriggerEventsByName.TryGetValue(on, out var ev))
        { why = $"trigger event '{on}' not implemented in Phase 2"; return null; }
        if (DslVocabulary.TriggerEventsSince.TryGetValue(on, out var evSince) && !v06Words) // G1/0.3.26: a later-MINOR value (valuesSince); never a pre-0.6 word
        { why = $"trigger event '{on}' needs a v0.6+ file (schemaVersion {evSince} or later)"; return null; }
        // 0.3.26 (v0.19): further events of the same ability (603.2c). Object events only (the checker's orOn values and constraint
        // orOnNeedsObjectEvent); repeats collapse (one occurrence triggers the ability once).
        List<TriggerEvent>? orOn = null;
        if (tr.TryGetProperty("orOn", out var ooEl))
        {
            if (!v06Words || ooEl.ValueKind != JsonValueKind.Array) { why = "trigger orOn needs a v0.19 file"; return null; }
            orOn = new List<TriggerEvent>();
            foreach (var x in ooEl.EnumerateArray())
            {
                string xs = x.ValueKind == JsonValueKind.String ? x.GetString()! : "";
                if (!DslVocabulary.SelfScopedTriggerEventSet.Contains(xs) || !DslVocabulary.TriggerEventsByName.TryGetValue(xs, out var xev))
                { why = $"trigger orOn event '{xs}' not implemented"; return null; }
                if (xev != ev && !orOn.Contains(xev)) orOn.Add(xev);
            }
            if (!DslVocabulary.SelfScopedTriggerEventSet.Contains(on)) { why = $"trigger orOn needs an object event (not '{on}')"; return null; }
            if (orOn.Count == 0) orOn = null;
        }
        string scope = tr.TryGetProperty("scope", out var sEl) && sEl.ValueKind == JsonValueKind.String ? sEl.GetString()! : "self";
        bool selfOnly = DslVocabulary.SelfScopedTriggerEventSet.Contains(on);
        // E1: a reduced v0.6+ card's watcher source (V06Tables.WatcherSource); never reachable from a pre-0.6 file.
        Selector? watch = null;
        bool oneOrMore = tr.TryGetProperty("oneOrMore", out var omEl) && omEl.ValueKind == JsonValueKind.True;
        // E2: damage qualifiers (v0.10), only from a reduced v0.6+ card (the checker pairs them with dealsDamage).
        bool combat = v06Words && tr.TryGetProperty("combat", out var cbEl) && cbEl.ValueKind == JsonValueKind.True;
        Selector? recipient = v06Words && tr.TryGetProperty("recipient", out var rcEl) && rcEl.ValueKind == JsonValueKind.Object ? Selectors.Parse(rcEl) : null;
        if (scope == "watcher")
        {
            if (!v06Words || !V06Tables.WatcherEvents.Contains(on, StringComparer.Ordinal) || !tr.TryGetProperty("watcherSource", out var wsEl))
            { why = $"trigger scope 'watcher' not implemented for '{on}'"; return null; }
            if (ev == TriggerEvent.LeavesGraveyard && !E9aLists.IsLeavesGraveyard(tr, wsEl)) { why = E9aLists.LeavesGraveyardRefused; return null; } // E9a row 6
            watch = Selectors.Parse(ev == TriggerEvent.LeavesGraveyard ? E9aLists.WithoutZone(wsEl) : wsEl);
            scope = "self"; // passes the legacy event/scope gate below; Source decides the runtime path
        }
        if (selfOnly && scope != "self") { why = $"trigger scope '{scope}' not implemented for '{on}' in Phase 2"; return null; }
        if (!selfOnly && !DslVocabulary.TriggerScopeSet.Contains(scope))
        { why = $"trigger scope '{scope}' unknown (scopes: {string.Join(", ", DslVocabulary.TriggerScopes)})"; return null; }
        string? ifControls = null;
        bool requiresCommander = false;
        if (a.TryGetProperty("interveningIf", out var ii) && ii.ValueKind == JsonValueKind.Object)
        {
            string cond = ii.TryGetProperty("condition", out var cEl) && cEl.ValueKind == JsonValueKind.String ? cEl.GetString()! : "";
            if (cond == "controlsCommander")
            {
                if (ii.TryGetProperty("permanent", out _))
                { why = "controlsCommander takes no 'permanent' (commander is designated at game setup)"; return null; }
                requiresCommander = true;
            }
            else
            {
                if (!DslVocabulary.ConditionSet.Contains(cond))
                { why = $"intervening-if condition '{cond}' unknown (conditions: {string.Join(", ", DslVocabulary.Conditions)})"; return null; }
                if (!ii.TryGetProperty("permanent", out var pEl) || pEl.ValueKind != JsonValueKind.String)
                { why = "intervening-if needs a 'permanent' id (controls+permanent only in Phase 2)"; return null; }
                ifControls = pEl.GetString();
            }
        }
        TurnStep? delayed = null;
        if (a.TryGetProperty("delayUntil", out var dEl) && dEl.ValueKind == JsonValueKind.String)
        {
            string d = dEl.GetString()!;
            if (!DslVocabulary.DefinedDelayStepSet.Contains(d))
            { why = $"delay step '{d}' unknown (steps: {string.Join(", ", DslVocabulary.DefinedDelaySteps)})"; return null; }
            if (!DslVocabulary.DelayStepSet.Contains(d))
            { why = $"delay until '{d}' not implemented in Phase 2"; return null; }
            delayed = d == "upkeep" ? TurnStep.Upkeep : TurnStep.End;
        }
        // 0.3.36 (v0.25, §8.2, INT-23): blocks / becomesBlocked with a partner quality ("a creature with deathtouch").
        Selector? partner = null;
        if (tr.TryGetProperty("partner", out var ptEl))
        {
            if (!v06Words || ptEl.ValueKind != JsonValueKind.Object) { why = "trigger partner needs a v0.25 file"; return null; }
            if (!(ev is TriggerEvent.Blocks or TriggerEvent.BecomesBlocked) || watch != null || (orOn != null && orOn.Any(x => x is not (TriggerEvent.Blocks or TriggerEvent.BecomesBlocked))))
            { why = "trigger partner needs a self 'blocks' or 'becomesBlocked' trigger"; return null; }
            partner = Selectors.Parse(ptEl);
        }
        // 0.3.36 (v0.25, §8.3): Celestial Armor's attach-then-grant is the one two-effect triggered shape.
        bool attachThenGrant = v06Words && a.TryGetProperty("effects", out var ef2) && ef2.ValueKind == JsonValueKind.Array && ef2.GetArrayLength() == 2
            && ef2[0].TryGetProperty("node", out var n0) && n0.GetString() == "attach" && ef2[0].TryGetProperty("attachment", out var at0) && at0.ValueKind == JsonValueKind.String && at0.GetString() == "self"
            && ef2[1].TryGetProperty("node", out var n1) && n1.GetString() == "grantKeyword" && ef2[1].TryGetProperty("target", out var t1) && t1.ValueKind == JsonValueKind.String && t1.GetString() == "chosenTarget"; // reduced shape of V06Tables.IsAttachThenGrantShape
        // 0.3.42 (v0.28, §5): Genji Glove's "untap it. After this phase, there is an additional combat phase." (reduced shape of
        // V06Tables.IsUntapThenExtraCombatShape).
        bool untapThenExtra = v06Words && a.TryGetProperty("effects", out var ef3) && ef3.ValueKind == JsonValueKind.Array && ef3.GetArrayLength() == 2
            && ef3[0].TryGetProperty("node", out var u0) && u0.GetString() == "untap" && ef3[1].TryGetProperty("node", out var u1) && u1.GetString() == "additionalCombatPhase";
        // 0.3.42 (v0.28, §10; 603.12): Thorin's attach any number of Equipment, then a reflexive trigger (V06Tables.IsAttachThenReflexiveShape).
        bool attachThenReflexive = v06Words && a.TryGetProperty("effects", out var ef4) && V06Tables.IsAttachThenReflexiveShape(ef4);
        // 0.3.46 (v0.30, D81; 608.2c): a list of untargeted effects run in order by the one effect runner, each with its own flags.
        bool effectList = v06Words && !attachThenGrant && !untapThenExtra && !attachThenReflexive && a.TryGetProperty("effects", out var ef5)
            && ef5.ValueKind == JsonValueKind.Array && ef5.GetArrayLength() >= 2 && ef5.GetArrayLength() <= DslVocabulary.EffectListLengthsSince.Keys.Max(); // 0.3.51: 3 from v0.35 (the checker gates the MINOR)
        if (!a.TryGetProperty("effects", out var ef) || ef.ValueKind != JsonValueKind.Array || (ef.GetArrayLength() != DslVocabulary.EffectsFor("trigger") && !attachThenGrant && !untapThenExtra && !attachThenReflexive && !effectList))
        { why = "trigger needs exactly 1 effect in Phase 2"; return null; }
        var e = ef[0];
        string node = e.TryGetProperty("node", out var nEl) && nEl.ValueKind == JsonValueKind.String ? nEl.GetString()! : "";
        string tgt = e.TryGetProperty("target", out var tEl) && tEl.ValueKind == JsonValueKind.String ? tEl.GetString()! : "";
        TriggerDef? td0;
        if (v06Words && DescribedTargets.MarkedList(ef))
        {
            // D127 (603.3d): one effect on a described target, or on this permanent: a list of one, run by the one effect runner.
            if (DescribedTargets.Lower(ef[0], out why) is not { } said) return null;
            td0 = new TriggerDef(ev, CardEffect.EffectList, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                TargetSpec: said[0].TargetQuality, Pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, ListUsesTriggerObject(said) ? "triggerObject" : "", List: said));
        }
        else if (v06Words && AbilityShapes.Of("triggered", ef) is { } whole)
        {
            // E10: judged and lowered whole; run by the one effect runner, like every list.
            if (delayed != null || partner != null) { why = $"'{whole.Name}' needs a trigger that is not delayed and has no partner"; return null; }
            var wl = AbilityShapes.Lower(whole, ef);
            td0 = new TriggerDef(ev, CardEffect.EffectList, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                Pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, ListUsesTriggerObject(wl) ? "triggerObject" : "", List: wl), TargetSpec: Sagas.TargetSpec(whole.Name) ?? V06Tables.TriggerListTargetSpec(ef)); // D118; D105: a listed effect's chosen target (603.3d)
            why = null;
        }
        else if (v06Words && V06Tables.IsCounterThenExileShape(ef))
        {
            // E9b (603.12, 508.5, 610.3): the counter, then the reflexive ability with its own target; the exile and its link as in Banishing Light.
            if (delayed != null || watch != null || partner != null || ev != TriggerEvent.Attacks) { why = "a counter, then an exile of a creature defending player controls, needs exactly 'whenever this attacks'"; return null; }
            var exile = new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, GameEngine.DefendingPlayerWord, List: ImmutableArray.Create(
                new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "permanent", null, null, ZoneReturnWords.ExileUntil, Destination: Zone.Exile),
                new AbilityEffect(CardEffect.MoveZoneTo, 0, 0, "", null, null, ZoneReturnWords.MovedByPreviousEffect, Destination: Zone.Battlefield, Under: "owner", Until: "sourceLeaves")));
            td0 = new TriggerDef(ev, CardEffect.EffectList, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                Pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, "", ReflexiveTargetSpec: V06Tables.PowerBelowSourceSpec, List: ImmutableArray.Create(
                    new AbilityEffect(CardEffect.AddCounters, 1, 0, "", null, "p1p1", "self"),
                    new AbilityEffect(CardEffect.WhenPaid, 0, 0, "", null, null, GameEngine.DefendingPlayerWord, Reflexive: exile, ReflexiveTargetSpec: V06Tables.PowerBelowSourceSpec))));
            why = null;
        }
        else if (attachThenReflexive)
        {
            // 0.3.42 (v0.28, §10): the Equipment group and the creature are chosen targets (603.3d); the reflexive trigger's damage is
            // dealt by that creature (DamageSource triggerObject) and is its power on resolution (608.2h, statOf of the trigger object).
            if (delayed != null || watch != null || partner != null) { why = "attach-then-reflexive needs a self trigger, not delayed"; return null; }
            var dmg = ef[1].GetProperty("ability").GetProperty("effects")[0];
            var reflex = new AbilityEffect(CardEffect.DamageAny, 0, 0, "", null, null, "chosenTarget",
                Amount: new ComputedAmount("statOf", Stat: "power", Ref: "triggerObject"), DamageSource: "triggerObject");
            td0 = new TriggerDef(ev, CardEffect.AttachManyThenReflexive, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                TargetSpec: e.GetProperty("to").GetRawText(),
                Pump: new AbilityEffect(CardEffect.AttachManyThenReflexive, 0, 0, "", null, null, "",
                    GroupTargetSpec: e.GetProperty("attachment").GetRawText(), Reflexive: reflex, ReflexiveTargetSpec: dmg.GetProperty("target").GetRawText()));
            why = null;
        }
        else if (effectList)
        {
            if (delayed != null || partner != null) { why = "a triggered effect list needs a trigger that is not delayed and has no partner"; return null; }
            var tl = TryEffectList(ef, "triggered", out why, cardId, oracleId, extra);
            if (tl == null) return null;
            td0 = new TriggerDef(ev, CardEffect.EffectList, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                TargetSpec: V06Tables.TriggerListTargetSpec(ef), // 0.3.53 (v0.36, E7a, D87; 603.3d): the one chosen target of the list, if any
                Pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, ListUsesTriggerObject(tl.Value) ? "triggerObject" : "", List: tl));
        }
        else if (v06Words && ef.GetArrayLength() == 1 && V06Tables.TriggerSingleTargetNodes.Contains(node) && V06Tables.TriggerListTargetSpec(ef) is string oneSpec)
        {
            // 0.3.53 (v0.36, E7a, D87; 603.3d, 701.26a, 611.2a): "[you may] tap target ...", "target creature gets/gains ...": a list of one, so
            // there is one runner for every effect on a trigger's chosen target (addCounters and damage keep their 0.3.37 path when alone).
            if (delayed != null || partner != null) { why = $"{node} on a chosen target needs a trigger that is not delayed and has no partner"; return null; }
            var ol = TryEffectList(ef, "triggered", out why, cardId, oracleId, extra);
            if (ol == null) return null;
            td0 = new TriggerDef(ev, CardEffect.EffectList, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                TargetSpec: oneSpec, Pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, "", List: ol));
        }
        else if (v06Words && node == "rollDice" && ef.GetArrayLength() == 1 && e.TryGetProperty("results", out _))
        {
            // 0.3.51 (v0.35, D86; 706.3a): "roll a dN" with a results table as the ability's one effect: a list of one (its rows run after it).
            if (delayed != null || partner != null) { why = "a results table needs a trigger that is not delayed and has no partner"; return null; }
            var rl = TryEffectList(ef, "triggered", out why, cardId, oracleId, extra);
            if (rl == null) return null;
            td0 = new TriggerDef(ev, CardEffect.EffectList, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                Pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, "", List: rl));
        }
        else if (v06Words && node is "scry" or "lookTop" or "exileTop" or CastFree.Node && ef.GetArrayLength() == 1)
        {
            // 0.3.50 (v0.34; 701.22a): "scry N" as the ability's one effect: a list of one, run by the one effect runner.
            if (delayed != null || partner != null) { why = $"{node} needs a trigger that is not delayed and has no partner"; return null; }
            var sl = TryEffectList(ef, "triggered", out why, cardId, oracleId, extra);
            if (sl == null) return null;
            td0 = new TriggerDef(ev, CardEffect.EffectList, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                Pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, "", List: sl));
        }
        else if (v06Words && node == "tap" && ef.GetArrayLength() == 1 && e.TryGetProperty("target", out var poEl) && V06Tables.IsPerOpponentTargetShape(poEl))
        {
            // E9b (603.3d, 115.1d): one optional target per opponent; the spec's "opponent" is narrowed to one player per question.
            if (delayed != null || partner != null) { why = "a target for each opponent needs a trigger that is not delayed and has no partner"; return null; }
            td0 = new TriggerDef(ev, CardEffect.EffectList, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                TargetSpec: "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"],\"controller\":\"opponent\"}",
                Pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, GameEngine.PerOpponentWord,
                    List: ImmutableArray.Create(new AbilityEffect(CardEffect.TapTarget, 0, 0, "", null, null, GameEngine.PerOpponentWord))));
            why = null;
        }
        else if (v06Words && node == "sacrifice" && ef.GetArrayLength() == 1 && e.TryGetProperty("target", out var psEl) && V06Tables.IsPlayerSacrificeShape(psEl))
        {
            // E9b (701.21a): "that player sacrifices a permanent of their choice": a list of one, chosen by the event's player as it resolves.
            if (delayed != null || partner != null) { why = "a sacrifice by the event's player needs a trigger that is not delayed and has no partner"; return null; }
            var ps = new AbilityEffect(CardEffect.Sacrifice, 1, 0, "", null, null, GameEngine.PlayerSacrificeWord, GroupSelector: "{\"of\":\"permanent\",\"controller\":\"you\"}");
            td0 = new TriggerDef(ev, CardEffect.EffectList, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                Pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, "", List: ImmutableArray.Create(ps)));
            why = null;
        }
        else if (v06Words && node == "moveZone" && e.TryGetProperty("target", out var chEl) && V06Tables.IsChosenShape(chEl))
        {
            // 0.3.48 (v0.32, D83; 608.2c): "return a [selector] to its owner's hand": the permanent is chosen as the ability resolves (not
            // targeted); one effect, run through the one effect runner (a list of one).
            Zone? cz = (e.TryGetProperty("destination", out var cdEl) && cdEl.ValueKind == JsonValueKind.String ? cdEl.GetString() : null) switch { "hand" => Zone.Hand, _ => null };
            if (delayed != null || partner != null) { why = "a chosen-permanent move needs a trigger that is not delayed and has no partner"; return null; }
            if (cz == null) { why = "moveZone of a chosen permanent: only destination 'hand' is implemented"; return null; }
            var ce = new AbilityEffect(CardEffect.MoveZoneTo, 1, 0, "", null, null, "chosen", GroupSelector: chEl.GetRawText(), Destination: cz,
                Optional: EffectFlag(e, "optional"));
            td0 = new TriggerDef(ev, CardEffect.EffectList, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                Pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, "", List: ImmutableArray.Create(ce)));
            why = null;
        }
        else if (v06Words && node == "moveZone" && e.TryGetProperty("target", out var ehEl) && V06Tables.IsExileHostTarget(ehEl))
        {
            // E9b row 11 (603.10a): "when this is put into a graveyard from the battlefield, exile equipped creature".
            if (delayed != null || partner != null || watch != null || ev != TriggerEvent.Dies || !V06Tables.IsExileHostShape(e))
            { why = "moveZone of the equipped creature: only an exile when this is put into a graveyard from the battlefield is implemented"; return null; }
            var he = new AbilityEffect(CardEffect.MoveZoneTo, 0, 0, "", null, null, ZoneReturnWords.LeftHost, Destination: Zone.Exile);
            td0 = new TriggerDef(ev, CardEffect.EffectList, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                Pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, ZoneReturnWords.LeftHost, List: ImmutableArray.Create(he)));
            why = null;
        }
        else if (v06Words && node == "moveZone" && e.TryGetProperty("target", out var dcEl) && (V06Tables.IsTriggerObjectRef(dcEl) || V06Tables.IsDiedCardOfSubtype(dcEl)))
        {
            // E8a row 4 (603.10a, 400.7e): "whenever another [creature] dies, return it to its owner's hand".
            if (delayed != null || partner != null) { why = "a return of the card that died needs a trigger that is not delayed and has no partner"; return null; }
            if (!V06Tables.DiedCardReturnOk(tr, e)) { why = "moveZone of the trigger object: only the card of another permanent that died, to its owner's hand, is implemented"; return null; }
            var de = V06Tables.IsDiedCardOfSubtype(dcEl) // E9b row 10: "return that card to the battlefield under your control if it's a Samurai card"
                ? new AbilityEffect(CardEffect.MoveZoneTo, 0, 0, "", null, null, ZoneReturnWords.DiedCard, Destination: Zone.Battlefield, Under: "you",
                    GroupSelector: "{\"of\":\"card\",\"subtypes\":" + dcEl.GetProperty("subtypes").GetRawText() + "}")
                : new AbilityEffect(CardEffect.MoveZoneTo, 0, 0, "", null, null, ZoneReturnWords.DiedCard, Destination: Zone.Hand);
            td0 = new TriggerDef(ev, CardEffect.EffectList, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                Pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, "triggerObject", List: ImmutableArray.Create(de)));
            why = null;
        }
        else if (v06Words && node == "moveZone" && e.TryGetProperty("target", out var zrEl) && zrEl.ValueKind == JsonValueKind.Object
                 && (V06Tables.IsGraveyardCardTargetShapeV33(zrEl) || (V06Tables.IsExileUntilTargetShape(zrEl) && e.TryGetProperty("until", out _))))
        {
            // 0.3.49 (v0.33, walkthrough 2026-12-18-batch6a-part2 §4, D84): a zone return with a chosen target. A card in your graveyard
            // to the battlefield or your hand (Forge Anew, Ironsoul Enforcer); or Banishing Light's "exile target ... until ~ leaves the
            // battlefield" (610.3): the exile, then the link that returns the card (the second effect, read by one watcher).
            if (delayed != null || partner != null) { why = "a zone return needs a trigger that is not delayed and has no partner"; return null; }
            if (EffectFlag(e, "optional")) { why = "an optional zone return not implemented"; return null; }
            Zone? zz = (e.TryGetProperty("destination", out var zdEl) && zdEl.ValueKind == JsonValueKind.String ? zdEl.GetString() : null) switch
            { "battlefield" => Zone.Battlefield, "hand" => Zone.Hand, "exile" => Zone.Exile, _ => null };
            bool gy = V06Tables.IsGraveyardCardTargetShapeV33(zrEl);
            if (zz == null || (gy ? zz == Zone.Exile : zz != Zone.Exile)) { why = "zone return: destination not implemented in this shape"; return null; }
            var zsel = new System.Text.Json.Nodes.JsonObject();
            foreach (var p in zrEl.EnumerateObject()) if (p.Name != "zone") zsel[p.Name] = System.Text.Json.Nodes.JsonNode.Parse(p.Value.GetRawText());
            var zl = gy
                ? ImmutableArray.Create(new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "card", null, null, ZoneReturnWords.GraveyardCard, Destination: zz))
                : ImmutableArray.Create(new AbilityEffect(CardEffect.MoveZoneTo, 0, 1, "permanent", null, null, ZoneReturnWords.ExileUntil, Destination: Zone.Exile),
                    new AbilityEffect(CardEffect.MoveZoneTo, 0, 0, "", null, null, ZoneReturnWords.MovedByPreviousEffect, Destination: Zone.Battlefield, Under: "owner", Until: "sourceLeaves"));
            td0 = new TriggerDef(ev, CardEffect.EffectList, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                TargetSpec: zsel.ToJsonString(), Pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, "", List: zl));
            why = null;
        }
        else td0 = TryTriggerEffect(e, node, tgt, ev, ifControls, delayed, requiresCommander, watch, oneOrMore, combat, recipient, scope, v06Words, out why, cardId, oracleId, extra);
        // 0.3.31 (ruling 767b7d2, Second Opinion finding 1): a delayed trigger carries no "you may" (DelayedTrigger has no Optional
        // and FireDueDelayed passes none: the question would never be asked). Named, like createToken/attach/sacrifice/pump/rollDice.
        if (td0 != null && delayed != null && EffectFlag(e, "optional") && (TestDelayedAblation & DelayedAblation.AcceptOptional) == 0)
        { why = "delayed trigger optional (\"you may\") not implemented"; return null; }
        if (td0 != null && EffectFlag(e, "optional") && !effectList && td0.Effect != CardEffect.EffectList) td0 = td0 with { Optional = true }; // 0.3.29 (v0.22): "you may" (603.5); a list's flags ride on each effect
        if (td0 is { Effect: CardEffect.AttackingCopies }) td0 = td0 with { Optional = false }; // 0.3.42 (§9): myriad asks once per opponent
        if (td0 != null && attachThenGrant)
        {
            if (td0.Effect != CardEffect.AttachSourceTo || delayed != null) { why = "trigger attach-then-grant not implemented in this shape"; return null; }
            var g = ef[1];
            if (EffectFlag(g, "optional") || EffectFlag(g, "ifYouDid")) { why = "an optional second effect not implemented"; return null; }
            var kws = TriggerKeywords(g, out string? kwhy);
            if (kws == null) { why = kwhy; return null; }
            td0 = td0 with { Pump = new AbilityEffect(CardEffect.GrantKeyword, 0, 0, "", null, null, "chosenTarget", Keyword: kws.Value[0], Keywords: kws,
                Duration: g.TryGetProperty("duration", out var gdu) && gdu.ValueKind == JsonValueKind.String ? gdu.GetString() : "untilEndOfTurn") };
        }
        if (td0 != null && untapThenExtra)
        {
            if (td0.Effect != CardEffect.UntapTriggerObject || delayed != null || EffectFlag(ef[1], "optional") || EffectFlag(ef[1], "ifYouDid")
                || ef[1].EnumerateObject().Any(p => p.Name != "node"))
            { why = "trigger untap-then-additional-combat not implemented in this shape"; return null; }
            td0 = td0 with { Effect = CardEffect.ExtraCombat };
        }
        if (td0 != null && partner != null) td0 = td0 with { Partner = partner };
        // 0.3.36: a trigger object exists only for a watcher (of a permanent event) or a partnered block trigger. 0.3.37: any watcher
        // event but castSpell (its object is a spell); also for a damage `source`.
        if ((td0?.Pump?.Word == "triggerObject" || td0?.Pump?.DamageSource == "triggerObject")
            && !(partner != null || (watch != null && ev == TriggerEvent.Attacks) || (watch != null && AbilityShapes.Of("triggered", ef) != null)
                 || (watch != null && ev == TriggerEvent.Dies && td0.Pump.List is { Length: 1 } dl && dl[0].Effect == CardEffect.MoveZoneTo) // E8a row 4
                 || (watch != null && ev is not (TriggerEvent.CastSpell or TriggerEvent.LeavesGraveyard) && IsB2TriggerObjectEffect(td0.Pump))))
        { why = "an effect on the trigger object needs a watcher of 'attacks' or a 'partner'"; return null; }
        if (td0 != null && v06Words)
        {
            // 0.3.37 (v0.26): attacks alone (506.5), becomesTarget's `by`, "if it entered untapped", and a v0.6 intervening-if.
            bool alone = tr.TryGetProperty("alone", out var alEl) && alEl.ValueKind == JsonValueKind.True;
            if (alone && ev != TriggerEvent.Attacks) { why = "trigger alone needs 'attacks'"; return null; }
            Selector? by = tr.TryGetProperty("by", out var byEl) && byEl.ValueKind == JsonValueKind.Object ? Selectors.Parse(byEl) : null;
            if (by != null && ev != TriggerEvent.BecomesTarget && !(orOn?.Contains(TriggerEvent.BecomesTarget) ?? false)) { why = "trigger by needs 'becomesTarget'"; return null; }
            // 0.3.42 (§8): `of` at `by` is the kind of thing that targets: spell (601.2c), or player/any for a spell or an ability.
            if (by?.Of is "card" or "permanent") { why = $"trigger by of '{by.Of}' not implemented (spell, player or any)"; return null; }
            string? entered = tr.TryGetProperty("entered", out var enEl) && enEl.ValueKind == JsonValueKind.String ? enEl.GetString() : null;
            if (entered != null && (ev != TriggerEvent.EntersBattlefield || watch != null || entered is not ("tapped" or "untapped")))
            { why = "trigger entered needs a self 'entersBattlefield'"; return null; }
            string? cond = a.TryGetProperty("interveningIfV06", out var ivEl) && ivEl.ValueKind == JsonValueKind.String ? ivEl.GetString() : null;
            if (cond != null)
            {
                using var cd = JsonDocument.Parse(cond);
                string ck = cd.RootElement.TryGetProperty("condition", out var ckEl) && ckEl.ValueKind == JsonValueKind.String ? ckEl.GetString()! : "";
                if (ck == Monarch.NoMonarch) { if (cd.RootElement.EnumerateObject().Count() != 1) { why = $"{ck} takes no fields"; return null; } } // D112
                else if (ck == "firstCombatPhase") { if (cd.RootElement.EnumerateObject().Count() != 1) { why = "firstCombatPhase takes no fields"; return null; } } // 0.3.42 (§5)
                else if (ck == Prepared.Condition) { } // D119: its fields are judged by the checker
                else if (ck is not ("controls" or "is") || !cd.RootElement.TryGetProperty("selector", out _)) { why = $"intervening-if '{ck}' not implemented"; return null; }
            }
            // 0.3.38 (v0.27, §5; 508.3d): at least N matching attackers declared, one trigger for the declaration.
            if (watch != null && (!watch.AnyKeywords.IsDefaultOrEmpty || !watch.NotKeywords.IsDefaultOrEmpty) && ev is not (TriggerEvent.Attacks or TriggerEvent.EntersBattlefield))
            { why = "a watcher's keyword filter is implemented on 'attacks' and 'entersBattlefield' only"; return null; } // 0.3.46: entersBattlefield (Dragon Tempest)
            int atLeast = tr.TryGetProperty("atLeast", out var alnEl) && alnEl.TryGetInt32(out int aln) ? aln : 0;
            if (atLeast != 0 && (ev != TriggerEvent.Attacks || watch == null || alone || atLeast < 2)) { why = "trigger atLeast needs a watcher of 'attacks' and N >= 2"; return null; }
            // 0.3.42 (v0.28, walkthrough §1.6): "whenever a source you control deals N or more damage": the committed final amount
            // of one source's damage to one recipient (after Torbran and prevention; Worship leaves Amount alone, 120.4c).
            int amountAtLeast = tr.TryGetProperty("amountAtLeast", out var aalEl) && aalEl.TryGetInt32(out int aal) ? aal : 0;
            if (amountAtLeast != 0)
            {
                if (ev != TriggerEvent.DealsDamage || watch == null || amountAtLeast < 1) { why = "trigger amountAtLeast needs a watcher of 'dealsDamage' and N >= 1"; return null; }
                if (!tr.TryGetProperty("watcherSource", out var aws) || aws.EnumerateObject().Any(p => p.Name is not ("of" or "controller"))
                    || !aws.TryGetProperty("of", out var awo) || awo.GetString() != "any")
                { why = "trigger amountAtLeast takes a source of 'any' with only 'controller'"; return null; }
            }
            td0 = td0 with { Alone = alone, By = by, EnterState = entered, Condition = cond, AtLeast = atLeast, Nth = ev == TriggerEvent.CastSpell && tr.TryGetProperty("nth", out var nthEl) && nthEl.TryGetInt32(out int nth) ? nth : 0, OrCopied = ev == TriggerEvent.CastSpell && tr.TryGetProperty("orCopied", out var ocEl) && ocEl.ValueKind == JsonValueKind.True, OneOrMore = td0.OneOrMore || atLeast > 0, AmountAtLeast = amountAtLeast };
        }
        return td0 == null ? null : orOn == null ? td0 : td0 with { OrOn = orOn };
    }

    /// <summary>0.3.37: the batch 2 effects that read the trigger object (any watcher of a permanent event).</summary>
    private static bool IsB2TriggerObjectEffect(AbilityEffect p)
        => p.DamageSource == "triggerObject" || (p.Word == "triggerObject" && p.Effect is CardEffect.AddCounters or CardEffect.Pump or CardEffect.GrantKeyword or CardEffect.AttachSourceTo); // 0.3.46 (v0.30): Dragon Tempest's haste

    /// <summary>0.3.36: a grantKeyword effect's keywords (`keyword` or `keywords`), known keywords only.</summary>
    private static ImmutableArray<string>? TriggerKeywords(JsonElement g, out string? why)
    {
        why = null;
        var list = new List<string>();
        if (g.TryGetProperty("keyword", out var k1) && k1.ValueKind == JsonValueKind.String) list.Add(k1.GetString()!);
        if (g.TryGetProperty("keywords", out var ks) && ks.ValueKind == JsonValueKind.Array)
            foreach (var x in ks.EnumerateArray()) if (x.ValueKind == JsonValueKind.String) list.Add(x.GetString()!);
        list = list.Select(k => k.Trim().ToLowerInvariant().Replace("-", "_")).Distinct().ToList();
        if (list.Count == 0) { why = "grantKeyword needs a keyword"; return null; }
        foreach (var k in list) if (!DslVocabulary.KeywordSet.Contains(k)) { why = $"grantKeyword keyword '{k}' unknown"; return null; }
        return list.ToImmutableArray();
    }

    /// <summary>0.3.29 (v0.22): an effect's `optional` / `ifYouDid` flag (absent = false).</summary>
    internal static bool EffectFlag(JsonElement e, string f) => e.TryGetProperty(f, out var v) && v.ValueKind == JsonValueKind.True;

    private static TriggerDef? TryTriggerEffect(JsonElement e, string node, string tgt, TriggerEvent ev, string? ifControls, TurnStep? delayed,
        bool requiresCommander, Selector? watch, bool oneOrMore, bool combat, Selector? recipient, string scope, bool v06Words, out string? why,
        string cardId = "", string oracleId = "", List<CardDefinition>? extra = null)
    {
        why = null;
        if (node == "createToken") // 0.3.27 (v0.20, ruling 708cf4d item 2): "create a 5/4 red and green Dragon Spirit creature token"
        {
            if (!v06Words || extra == null) { why = "trigger effect 'createToken' needs a v0.20 file"; return null; }
            if (tgt != "you") { why = $"trigger createToken for '{tgt}' not implemented"; return null; }
            if (delayed != null) { why = "delayed trigger createToken not implemented"; return null; }
            if (!TryTokenDef(e, cardId, oracleId, extra, out string? tid, out string? terr)) { why = terr; return null; }
            int count = e.TryGetProperty("count", out var tcEl) && tcEl.TryGetInt32(out int tcn) ? tcn : 1;
            if (count < 1) { why = "createToken needs count >= 1"; return null; }
            // 0.3.46 (v0.30, The Reaver Cleaver: "that many"): a count of kind eventAmount is the damage dealt, stamped on the queued
            // trigger (D70, 603.2g, 120.3); before 0.3.46 it read as 1.
            bool tokFromEvent = e.TryGetProperty("computedAmounts", out var tcm) && tcm.ValueKind == JsonValueKind.Object && tcm.TryGetProperty("count", out var tca)
                && tca.ValueKind == JsonValueKind.Object && tca.TryGetProperty("kind", out var tck) && tck.ValueKind == JsonValueKind.String && tck.GetString() == "eventAmount";
            if (tokFromEvent && ev is not (TriggerEvent.DealsDamage or TriggerEvent.IsDealtDamage)) { why = "createToken count eventAmount implemented on damage events only"; return null; }
            AbilityEffect? tokPump = tokFromEvent ? new AbilityEffect(CardEffect.CreateToken, 0, 0, "", null, null, "you", AmountFromEvent: true) : null;
            return new TriggerDef(ev, CardEffect.CreateToken, count, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, TokenId: tid, Pump: tokPump);
        }
        if (node == "attach") // 0.3.28 (v0.21, ruling 55a36c4, walkthrough §B): "attach target Equipment you control ... to it" (Frodo)
        {
            if (!v06Words) { why = "trigger effect 'attach' needs a v0.21 file"; return null; }
            string to = e.TryGetProperty("to", out var toEl) && toEl.ValueKind == JsonValueKind.String ? toEl.GetString()! : "";
            if (V06Tables.AttachTriggerObjectShape(e) is string ats)
            {
                // 0.3.53 (v0.36, E7a, D87; 701.3a-b, 301.5c): "attach this Equipment to it" (Hero's Blade: the host is the trigger object) and
                // "attach that Equipment to target creature you control" (Hammer of Nazahn: the attachment is the trigger object).
                if (delayed != null) { why = "delayed trigger attach not implemented"; return null; }
                return new TriggerDef(ev, CardEffect.AttachSourceTo, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                    TargetSpec: ats == "attachment" ? V06Tables.TriggerTargetSpecOf(toEl) : null,
                    Pump: new AbilityEffect(CardEffect.AttachSourceTo, 0, 0, "", null, null, "triggerObject"));
            }
            if (delayed != null && to != "self") { why = "delayed trigger attach not implemented"; return null; }
            // 0.3.35 (ruling deb93ed-card-pool; 301.5b, 701.3a): "attach this Equipment to target creature you control": the
            // attachment is the source ({self: true}, reduced to "self"), `to` the chosen target (manifest `triggerTarget.implementsAlso`;
            // the reducer carries it whole, never as a word).
            if (to != "self" && e.TryGetProperty("attachment", out var selfEl) && selfEl.ValueKind == JsonValueKind.String && selfEl.GetString() == "self")
            {
                if (!v06Words) { why = "trigger effect 'attach' needs a v0.21 file"; return null; }
                string? spec = toEl.ValueKind == JsonValueKind.Object && V06Tables.IsTriggerTargetShape(toEl) ? toEl.GetRawText() : null;
                if (spec == null) { why = $"trigger attach to '{(to != "" ? to : toEl.GetRawText())}' not implemented"; return null; }
                return new TriggerDef(ev, CardEffect.AttachSourceTo, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, TargetSpec: spec);
            }
            if (to != "self") { why = $"trigger attach to '{to}' not implemented"; return null; }
            if (!e.TryGetProperty("attachment", out var atEl) || atEl.ValueKind != JsonValueKind.Object || !V06Tables.IsTriggerTargetShape(atEl))
            { why = "trigger attach needs a chosen target as its attachment"; return null; }
            if (delayed != null) { why = "delayed trigger attach not implemented"; return null; }
            return new TriggerDef(ev, CardEffect.Attach, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, TargetSpec: atEl.GetRawText());
        }
        if (node == "untap") // 0.3.42 (v0.28, §5; 701.26b): "untap it" (the trigger object; Genji Glove)
        {
            if (!v06Words) { why = "trigger effect 'untap' needs a v0.28 file"; return null; }
            if (delayed != null) { why = "delayed trigger untap not implemented"; return null; }
            if (tgt != "triggerObject") { why = $"trigger untap '{tgt}' not implemented (the trigger object only)"; return null; }
            return new TriggerDef(ev, CardEffect.UntapTriggerObject, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope,
                Pump: new AbilityEffect(CardEffect.UntapTriggerObject, 0, 0, "", null, null, "triggerObject"));
        }
        if (node == "attackingCopies") // 0.3.42 (v0.28, §9; 702.116a): myriad's expansion (Blade of Selves)
        {
            if (!v06Words) { why = "trigger effect 'attackingCopies' needs a v0.28 file"; return null; }
            if (delayed != null || ev != TriggerEvent.Attacks || watch != null) { why = "attackingCopies needs a self 'attacks' trigger"; return null; }
            if (!(e.TryGetProperty("for", out var acf) && acf.ValueKind == JsonValueKind.String && acf.GetString() == "otherOpponents")
                || !(e.TryGetProperty("exileAtEndOfCombat", out var acx) && acx.ValueKind == JsonValueKind.True) || !EffectFlag(e, "optional")
                || EffectFlag(e, "ifYouDid") || e.EnumerateObject().Any(p => p.Name is not ("node" or "for" or "exileAtEndOfCombat" or "optional")))
            { why = "attackingCopies takes for otherOpponents, exileAtEndOfCombat true and optional true only"; return null; }
            return new TriggerDef(ev, CardEffect.AttackingCopies, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope);
        }
        if (node == "additionalCombatPhase") // 0.3.42 (v0.28, §5; 500.8): "after this phase, there is an additional combat phase"
        {
            if (!v06Words) { why = "trigger effect 'additionalCombatPhase' needs a v0.28 file"; return null; }
            if (delayed != null) { why = "delayed trigger additionalCombatPhase not implemented"; return null; }
            return new TriggerDef(ev, CardEffect.ExtraCombat, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope);
        }
        if (node == "mustBlock") // 0.3.42 (v0.28, §3, D78; 509.1c): "target creature blocks it this turn if able" (Grappling Hook)
        {
            if (!v06Words) { why = "trigger effect 'mustBlock' needs a v0.28 file"; return null; }
            if (delayed != null) { why = "delayed trigger mustBlock not implemented"; return null; }
            string? att = e.TryGetProperty("attacker", out var maEl) && maEl.ValueKind == JsonValueKind.Object && maEl.TryGetProperty("ref", out var mrEl)
                && mrEl.ValueKind == JsonValueKind.String ? mrEl.GetString() : maEl.ValueKind == JsonValueKind.String ? maEl.GetString() : null;
            if (att != "triggerObject") { why = $"mustBlock attacker '{att}' not implemented (the trigger object only)"; return null; }
            string? mspec = tgt == "targetCreature" ? "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}" : null;
            if (mspec == null && e.TryGetProperty("target", out var mtEl) && mtEl.ValueKind == JsonValueKind.Object && V06Tables.IsTriggerTargetShape(mtEl)
                && mtEl.TryGetProperty("types", out var mtyEl) && mtyEl.ValueKind == JsonValueKind.Array && mtyEl.EnumerateArray().Any(t => t.GetString() == "Creature"))
                mspec = mtEl.GetRawText();
            if (mspec == null) { why = "mustBlock needs a chosen target creature"; return null; }
            var mbe = new AbilityEffect(CardEffect.MustBlock, 0, 0, "", null, null, "triggerObject");
            return new TriggerDef(ev, CardEffect.MustBlock, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, Pump: mbe, TargetSpec: mspec);
        }
        if (node == "castFromGraveyard") // 0.3.42 (v0.28, §6; 601.3): "you may cast target enchantment card from your graveyard this turn"
        {
            if (!v06Words) { why = "trigger effect 'castFromGraveyard' needs a v0.28 file"; return null; }
            if (delayed != null) { why = "delayed trigger castFromGraveyard not implemented"; return null; }
            if (EffectFlag(e, "optional")) { why = "castFromGraveyard is itself a permission: 'optional' not implemented"; return null; }
            if (!e.TryGetProperty("target", out var gtEl) || !V06Tables.IsGraveyardCardTargetShape(gtEl))
            { why = "castFromGraveyard needs a chosen target card in your graveyard"; return null; }
            // The engine reads `zone` from the shape (of card = a graveyard card); Selectors has no zone field, so it is left out.
            var gsel = new System.Text.Json.Nodes.JsonObject();
            foreach (var p in gtEl.EnumerateObject()) if (p.Name != "zone") gsel[p.Name] = System.Text.Json.Nodes.JsonNode.Parse(p.Value.GetRawText());
            return new TriggerDef(ev, CardEffect.CastFromGraveyard, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, TargetSpec: gsel.ToJsonString());
        }
        if (node == "sacrifice") // 0.3.27 (v0.20, 701.21a): "sacrifice it" / "sacrifice ~", the ability's own source
        {
            if (!v06Words) { why = "trigger effect 'sacrifice' needs a v0.20 file"; return null; }
            if (tgt != "self") { why = $"trigger sacrifice of '{tgt}' not implemented (a chosen sacrifice is O-29)"; return null; }
            if (delayed != null) { why = "delayed trigger sacrifice not implemented"; return null; }
            return new TriggerDef(ev, CardEffect.Sacrifice, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope);
        }
        if (node == "transform") // 0.3.38 (v0.27, §4, D73; 701.27a): "transform ~", the ability's own source
        {
            if (!v06Words) { why = "trigger effect 'transform' needs a v0.27 file"; return null; }
            if (tgt != "self") { why = $"trigger transform of '{tgt}' not implemented"; return null; }
            if (delayed != null) { why = "delayed trigger transform not implemented"; return null; }
            return new TriggerDef(ev, CardEffect.Transform, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope);
        }
        if (node == "pump" && v06Words && e.TryGetProperty("target", out var gEl) && gEl.ValueKind == JsonValueKind.Object && V06Tables.IsGroupPumpShape(gEl))
        {
            if (delayed != null) { why = "delayed trigger pump not implemented"; return null; }
            string dur = e.TryGetProperty("duration", out var duEl) && duEl.ValueKind == JsonValueKind.String ? duEl.GetString()! : "untilEndOfTurn";
            int GInt(string f) => e.TryGetProperty(f, out var v) && v.TryGetInt32(out int n) ? n : 0;
            if (ComputedOf(e, "power") != null || ComputedOf(e, "toughness") != null) { why = "a group pump with a computed amount not implemented"; return null; }
            var ge = new AbilityEffect(CardEffect.Pump, 0, 0, "", null, null, "group", Power: GInt("power"), Toughness: GInt("toughness"), Duration: dur, GroupSelector: gEl.GetRawText());
            return new TriggerDef(ev, CardEffect.Pump, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, Pump: ge);
        }
        if (node == "pump") // 0.3.26 (v0.19): "it gets +N/+N until end of turn"; the activated pump effect on the ability's source
        {
            if (!v06Words) { why = "trigger effect 'pump' needs a v0.19 file"; return null; }
            bool pto = tgt == "triggerObject"; // 0.3.37 (v0.26): "it gets +1/+1" on the trigger object (Eiganjo Exemplar)
            if (tgt != "self" && !pto) { why = $"trigger pump target '{tgt}' not implemented"; return null; }
            if (delayed != null) { why = "delayed trigger pump not implemented"; return null; }
            string dur = e.TryGetProperty("duration", out var duEl) && duEl.ValueKind == JsonValueKind.String ? duEl.GetString()! : "untilEndOfTurn";
            int PInt(string f) => e.TryGetProperty(f, out var v) && v.TryGetInt32(out int n) ? n : 0;
            if (pto)
            {
                if (ComputedOf(e, "power") != null || ComputedOf(e, "toughness") != null) { why = "a pump of the trigger object with a computed amount not implemented"; return null; }
                var tpe = new AbilityEffect(CardEffect.Pump, 0, 0, "", null, null, "triggerObject", Power: PInt("power"), Toughness: PInt("toughness"), Duration: dur);
                return new TriggerDef(ev, CardEffect.Pump, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, Pump: tpe);
            }
            var pe = new AbilityEffect(CardEffect.Pump, 0, 0, "", null, null, "self", Power: PInt("power"), Toughness: PInt("toughness"), Duration: dur,
                PowerAmount: ComputedOf(e, "power"), ToughnessAmount: ComputedOf(e, "toughness"));
            return new TriggerDef(ev, CardEffect.Pump, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, Pump: pe);
        }
        // 0.3.36 (v0.25, §8.2-8.4): effects on the trigger object (Mirror Shield, Atarka) and a group pump (Nagao); carried in the
        // Pump slot to resolution (the trigger object's id is stamped on it when the trigger is queued).
        // 0.3.47 (v0.31, E6a part 1; 701.8a, 115.1, 603.3d): "destroy target [permanent | artifact | enchantment]": a chosen target of any
        // controller, by its word (the same chosen-target path as a triggered damage, D70); the target selector rides as TargetSpec.
        if (node == "destroy" && v06Words && DslVocabulary.TargetWordsSince.ContainsKey(tgt))
        {
            if (delayed != null) { why = "delayed trigger destroy not implemented"; return null; }
            string dspec2 = V06Tables.Default.Shorthands["target"][tgt];
            var dse = new AbilityEffect(CardEffect.DestroyTargetCreature, 0, 0, "", null, null, "chosenTarget");
            return new TriggerDef(ev, CardEffect.DestroyTargetCreature, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, Pump: dse, TargetSpec: dspec2);
        }
        if (node is "destroy" or "grantKeyword" && v06Words && tgt == "triggerObject")
        {
            if (delayed != null) { why = $"delayed trigger {node} not implemented"; return null; }
            string gdur = e.TryGetProperty("duration", out var gdEl) && gdEl.ValueKind == JsonValueKind.String ? gdEl.GetString()! : "untilEndOfTurn";
            AbilityEffect se;
            if (node == "destroy") se = new AbilityEffect(CardEffect.DestroyTargetCreature, 0, 0, "", null, null, "triggerObject");
            else
            {
                var kws = TriggerKeywords(e, out string? kwhy);
                if (kws == null) { why = kwhy; return null; }
                se = new AbilityEffect(CardEffect.GrantKeyword, 0, 0, "", null, null, "triggerObject", Keyword: kws.Value[0], Keywords: kws, Duration: gdur);
            }
            return new TriggerDef(ev, se.Effect, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, Pump: se);
        }
        if (node == "rollDice") // 0.3.30 (v0.23, 706): "roll a d20"; the activated roll effect, carried in the Pump slot to resolution
        {
            if (!v06Words) { why = "trigger effect 'rollDice' needs a v0.23 file"; return null; }
            if (tgt != "you") { why = $"trigger rollDice for '{tgt}' not implemented"; return null; }
            if (delayed != null) { why = "delayed trigger rollDice not implemented"; return null; }
            int sides = e.TryGetProperty("sides", out var sdEl) && sdEl.TryGetInt32(out int sdn) ? sdn : 0;
            int dcount = e.TryGetProperty("count", out var dcEl) && dcEl.TryGetInt32(out int dcn) ? dcn : 1;
            if (sides < 2) { why = "rollDice needs sides >= 2"; return null; }
            if (dcount < 1) { why = "rollDice needs count >= 1"; return null; }
            var re = new AbilityEffect(CardEffect.RollDice, dcount, 0, "", "you", null, "you", Sides: sides);
            return new TriggerDef(ev, CardEffect.RollDice, dcount, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, Pump: re);
        }
        if (node == "search") // I (v0.15): Dwarven Recruiter's enters trigger
        {
            // 0.3.31 (ruling 767b7d2): a delayed trigger carries no search spec (DelayedTrigger has no Search; it would do nothing).
            if (delayed != null && (TestDelayedAblation & DelayedAblation.AcceptSearch) == 0) { why = "delayed trigger search not implemented"; return null; }
            if (!TrySearchSpec(e, out var tsp, out var tsw)) { why = tsw; return null; }
            return new TriggerDef(ev, CardEffect.Search, 0, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, Search: tsp);
        }
        if (node == "addCounters") // 0.3.37 (v0.26, walkthrough 2026-12-11-batch2 §4): +1/+1 or hone counters (122.1j) on a subject
        {
            if (!v06Words) { why = "trigger effect node 'addCounters' not implemented in Phase 2"; return null; } // pre-0.6 files keep their verdict
            if (delayed != null) { why = "delayed trigger addCounters not implemented"; return null; }
            string ck = e.TryGetProperty("kind", out var ckEl) && ckEl.ValueKind == JsonValueKind.String ? ckEl.GetString()! : "";
            if (ck is not ("p1p1" or "hone") && !NamedCounters.IsNamed(ck)) { why = $"trigger addCounters kind '{ck}' not implemented"; return null; }
            var cAmt = ComputedOf(e, "count");
            int cnt = e.TryGetProperty("count", out var cntEl) && cntEl.TryGetInt32(out int cnn) ? cnn : 0;
            if (cAmt == null && cnt < 1) { why = "addCounters needs count >= 1"; return null; }
            string? gsel = null, cspec = null, word;
            if (e.TryGetProperty("target", out var ctEl) && ctEl.ValueKind == JsonValueKind.Object)
            {
                if (V06Tables.IsGroupPumpShape(ctEl)) { word = "group"; gsel = ctEl.GetRawText(); }
                else if (V06Tables.IsTriggerTargetAnyShape(ctEl) && ctEl.GetProperty("of").GetString() != "player") { word = "chosenTarget"; cspec = ctEl.GetRawText(); }
                else { why = "trigger addCounters target not implemented"; return null; }
            }
            else if (V06Tables.TriggerTargetSpecOf(ctEl) is string cws && !cws.Contains("\"player\"") && !cws.Contains("\"any\"")) { word = "chosenTarget"; cspec = cws; } // 0.3.53 (v0.36): a chosen target by its word
            else word = tgt switch { "self" => "self", "triggerObject" => "triggerObject", "equippedCreature" => "host", _ => "" };
            if (word == "") { why = $"trigger addCounters target '{tgt}' not implemented"; return null; }
            var ae = new AbilityEffect(CardEffect.AddCounters, cnt, 0, "", null, ck, word, Amount: cAmt, GroupSelector: gsel);
            return new TriggerDef(ev, CardEffect.AddCounters, cnt, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, Pump: ae, TargetSpec: cspec);
        }
        bool fromEvent = e.TryGetProperty("computedAmounts", out var dcm) && dcm.ValueKind == JsonValueKind.Object && dcm.TryGetProperty("amount", out var dca)
            && dca.ValueKind == JsonValueKind.Object && dca.TryGetProperty("kind", out var dck) && dck.ValueKind == JsonValueKind.String && dck.GetString() == "eventAmount";
        string? dsrc = e.TryGetProperty("source", out var dsEl) && dsEl.ValueKind == JsonValueKind.String ? dsEl.GetString() : null;
        bool dObj = e.TryGetProperty("target", out var dtEl) && dtEl.ValueKind == JsonValueKind.Object;
        string? dgroup = node == "damage" && v06Words ? GroupTargetOf(e, tgt) : null; // 0.3.38 (v0.27, §5): damage to each [selector]
        // 0.3.38 (v0.27, §7.2, K3): "target creature" / "any target" by their word: the same chosen target as the object form (D70).
        string? dWordSpec = node == "damage" && v06Words ? tgt switch
        {
            "targetCreature" => "{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}",
            "targetAny" => "{\"mode\":\"target\",\"of\":\"any\"}",
            _ => tEl0Spec(e), // 0.3.53 (v0.36, E7a): target opponent, target player, target creature you control ...
        } : null;
        if (node == "damage" && v06Words && (tgt == "triggerPlayer" || dObj || dsrc != null || fromEvent || dgroup != null || dWordSpec != null)) // 0.3.37 (v0.26, §5.1-5.3)
        {
            if (delayed != null) { why = "delayed trigger damage not implemented"; return null; }
            if (dsrc != null && dsrc != "triggerObject") { why = $"damage source '{dsrc}' not implemented"; return null; }
            string? dspec = null; string dword;
            if (dgroup != null)
            {
                if (dsrc != null || fromEvent) { why = "damage to each [selector] with a source or an event amount not implemented"; return null; }
                dword = "group";
            }
            else if (dObj)
            {
                if (!V06Tables.IsTriggerTargetAnyShape(dtEl)) { why = "trigger damage target not implemented"; return null; }
                dword = "chosenTarget"; dspec = dtEl.GetRawText();
            }
            else if (dWordSpec != null) { dword = "chosenTarget"; dspec = dWordSpec; }
            else if (tgt == "triggerPlayer") dword = "triggerPlayer";
            else { why = $"trigger damage to '{tgt}' with a source or an event amount not implemented"; return null; }
            var dAmt = fromEvent ? null : ComputedOf(e, "amount");
            int dv = e.TryGetProperty("amount", out var dvEl) && dvEl.TryGetInt32(out int dvn) ? dvn : 0;
            if (!fromEvent && dAmt == null && dv < 1) { why = "damage needs amount >= 1"; return null; }
            var de = new AbilityEffect(CardEffect.DamageAny, fromEvent ? 0 : dv, 0, "", null, null, dword, Amount: dAmt, AmountFromEvent: fromEvent, DamageSource: dsrc, GroupSelector: dgroup);
            return new TriggerDef(ev, CardEffect.DamageAny, fromEvent ? 0 : dv, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, Pump: de, TargetSpec: dspec);
        }
        if (!DslVocabulary.DefinedEffectNodeSet.Contains(node))
        { why = $"trigger effect node '{node}' unknown"; return null; }
        if (!DslVocabulary.TriggerEffectNodeSet.Contains(node))
        { why = $"trigger effect node '{node}' not implemented in Phase 2"; return null; }
        // draw/gainLife carry their (single, you-targeted) legacy shape; damage/loseLife
        // take a fixed player set (no target selection exists for triggered abilities).
        if (!(DslVocabulary.TriggerShapes.TryGetValue(node, out var shapeWords) && shapeWords.Contains(tgt))
            && !(v06Words && DslVocabulary.TriggerShapesSince.ContainsKey(node + "." + tgt))) // 0.3.30: damage.self (the checker gates its version)
        {
            why = $"trigger effect target '{tgt}' not implemented for '{node}' in Phase 2"; // 0.3.48: always names the node (moveZone is a trigger node now, chosen mode only)
            return null;
        }
        int val = e.TryGetProperty("count", out var coEl) && coEl.TryGetInt32(out int cn) ? cn
            : e.TryGetProperty("amount", out var aEl) && aEl.TryGetInt32(out int an) ? an : 0;
        if (node == "addMana")
        {
            // G1 (605.1b): a triggered ability that adds mana isn't a mana ability unless it triggers from one; it uses the stack.
            // One color, an amount (default 1); orColors (a choice) isn't implemented in a trigger.
            if (e.TryGetProperty("orColors", out _)) { why = "trigger addMana orColors not implemented"; return null; }
            if (delayed != null) { why = "delayed trigger addMana not implemented"; return null; }
            foreach (var more in new[] { "spendOnly", "rider", "combinations", "keep", "fromCommanderIdentity", "couldProduce" }) // E10: refused by name, never ignored
                if (e.TryGetProperty(more, out _)) { why = $"trigger addMana {more} not implemented"; return null; }
            string col = e.TryGetProperty("color", out var colEl) && colEl.ValueKind == JsonValueKind.String ? colEl.GetString()! : "";
            if (ColorOf(col) is not ManaColor mc) { why = $"trigger addMana color '{col}' unknown"; return null; }
            if (!e.TryGetProperty("amount", out _)) val = 1;
            if (val < 1) { why = "trigger addMana needs amount >= 1"; return null; }
            return new TriggerDef(ev, CardEffect.AddMana, val, ifControls, delayed, TargetPlayer: tgt, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope, ManaColor: mc);
        }
        if (node == "draw" && val >= 1) return new TriggerDef(ev, CardEffect.DrawCards, val, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope);
        if (node == "gainLife" && val >= 1) return new TriggerDef(ev, CardEffect.GainLife, val, ifControls, delayed, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope);
        if (node == "damage" && val >= 1) return new TriggerDef(ev, CardEffect.DamageAny, val, ifControls, delayed, TargetPlayer: tgt, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope);
        if (node == "loseLife" && val >= 1) return new TriggerDef(ev, CardEffect.LoseLife, val, ifControls, delayed, TargetPlayer: tgt, RequiresCommander: requiresCommander, Source: watch, OneOrMore: oneOrMore, Combat: combat, Recipient: recipient, Scope: scope);
        why = $"trigger effect '{node}' needs count/amount >= 1";
        return null;
    }

    /// <summary>I (0.3.16, schema v0.15, walkthrough 2026-11-27-library-search §3-§8): the `search` node. The filter is a general
    /// selector over library cards; any field with no meaning in a library is a named rejection. A filter with a stated quality
    /// lets the searcher find fewer (701.23b); one with none forces the count (701.23d).</summary>
    internal static readonly string[] SearchFilterFields = { "anySubtypes", "anyTypes", "name", "notSubtypes", "notTypes", "of", "subtypes", "supertypes", "types", "anyOf" }; // anyOf: E8a row 6
    internal static readonly string[] SearchDestinations = { "battlefield", "battlefieldTapped", "exile", "graveyard", "hand", "libraryTop" };
    internal static readonly string[] SearchShuffles = { "after", "beforePlacing", "none" };
    /// <summary>0.3.53 (v0.36, E7a): the chosen-target selector a triggered damage's target word stands for, if it is one.</summary>
    private static string? tEl0Spec(JsonElement e) => e.TryGetProperty("target", out var t) && t.ValueKind == JsonValueKind.String ? V06Tables.TriggerTargetSpecOf(t) : null;
    private static bool TrySearchSpec(JsonElement e, out SearchSpec? spec, out string? why, string searcher = "you")
    {
        spec = null; why = null;
        if (!e.TryGetProperty("filter", out var fEl) || fEl.ValueKind != JsonValueKind.Object) { why = "search needs a filter selector"; return false; }
        foreach (var p in fEl.EnumerateObject())
            if (!SearchFilterFields.Contains(p.Name)) { why = $"search filter field '{p.Name}' not implemented (a library card has no {p.Name})"; return false; }
        var filter = Selectors.Parse(fEl);
        if (filter.Of != "card") { why = "search filter needs of: card"; return false; }
        bool quality = fEl.EnumerateObject().Any(p => p.Name != "of");
        int count = e.TryGetProperty("count", out var cEl) && cEl.TryGetInt32(out int cn) ? cn : 1;
        if (count < 1) { why = "search count must be at least 1"; return false; }
        bool Flag(string f) => e.TryGetProperty(f, out var v) && v.ValueKind == JsonValueKind.True;
        bool upTo = Flag("upTo"), anyNumber = Flag("anyNumber"), reveal = Flag("reveal");
        if (upTo && anyNumber) { why = "search: upTo and anyNumber are exclusive"; return false; }
        string? Str(string f) => e.TryGetProperty(f, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        string library = Str("library") ?? "you";
        if (library != searcher) { why = $"search library '{library}' not implemented"; return false; }
        string shuffle = Str("shuffle") ?? "";
        if (!SearchShuffles.Contains(shuffle)) { why = $"search shuffle '{shuffle}' unknown"; return false; }
        string? dest = Str("destination");
        var dests = e.TryGetProperty("destinations", out var dEl) && dEl.ValueKind == JsonValueKind.Array
            ? dEl.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString()! : "").ToList() : null;
        if ((dest == null) == (dests == null)) { why = "search needs exactly one of destination / destinations"; return false; }
        var all = dests ?? new List<string> { dest! };
        foreach (var d in all) if (!SearchDestinations.Contains(d)) { why = $"search destination '{d}' unknown"; return false; }
        if (dests != null && (anyNumber || dests.Count != count)) { why = "search destinations needs one entry per card (count), not anyNumber"; return false; }
        // J guard (0.3.17) lifted in 0.3.18 (ruling a47c668): a search's found cards enter as one simultaneous event
        // (GameEngine.ContinueMoves batch, walkthrough 2026-11-27 §A3a), so any number may go onto the battlefield.
        bool top = all.Contains("libraryTop");
        if (top != (shuffle == "beforePlacing") || (top && dests != null))
        { why = "search: libraryTop goes with shuffle beforePlacing (701.24b), as the only destination"; return false; }
        var then = dests != null ? System.Collections.Immutable.ImmutableArray.CreateRange(dests.Select(d => new SearchSlot(1, d))) : System.Collections.Immutable.ImmutableArray.Create(new SearchSlot(-1, dest!));
        spec = new SearchSpec(filter, !quality && !upTo && !anyNumber ? count : 0, anyNumber ? -1 : count, reveal, then, shuffle, library);
        return true;
    }

    private static bool TrySpellEffect(JsonElement e, string targets, bool isSpellCard, string cardId, string oracleId,
        List<CardDefinition> extra, out CardEffect effect, out int value,
        out int targetsRequired, out string targetType, out string? targetPlayer, out string? tokenId,
        out string? counterKind, out Zone? moveDest, out bool moveToTop,
        out string? copyNewTargets, out List<string>? copyExceptKw, out List<string>? copyExceptTy, out int copyPlus, out string? why)
    {
        effect = CardEffect.None; value = 0; targetsRequired = 0; targetType = "";
        targetPlayer = null; tokenId = null; counterKind = null; moveDest = null; moveToTop = false;
        copyNewTargets = null; copyExceptKw = null; copyExceptTy = null; copyPlus = 0; why = null;
        string node = e.TryGetProperty("node", out var nEl) && nEl.ValueKind == JsonValueKind.String ? nEl.GetString()! : "";
        string tgt = e.TryGetProperty("target", out var tEl) && tEl.ValueKind == JsonValueKind.String ? tEl.GetString()! : "";
        if (!DslVocabulary.DefinedEffectNodeSet.Contains(node) && !DslVocabulary.SpellEffectNodeSet.Contains(node)) // G1: grantKeyword (a v0.6+ node)
        { why = $"spell effect node '{node}' unknown"; return false; }
        if (!DslVocabulary.SpellEffectNodeSet.Contains(node))
        { why = $"spell effect node '{node}' with target '{tgt}'/targets '{targets}' not implemented in Phase 2"; return false; }
        if (node == "cantCast") // 0.3.42 (v0.28, §4; 101.2): "Your opponents can't cast spells this turn." (Silence); no target, so not a spellTriple
        {
            string Fld(string f) => e.TryGetProperty(f, out var fe) && fe.ValueKind == JsonValueKind.String ? fe.GetString()! : "";
            if (!isSpellCard) { why = "cantCast is a spell effect only"; return false; }
            if (Fld("players") != "opponents") { why = "spell cantCast: players 'opponents' only"; return false; }
            if (Fld("duration") != "untilEndOfTurn") { why = "spell cantCast: duration untilEndOfTurn only"; return false; }
            if (tgt != "" || targets != "none" && targets != "") { why = "spell cantCast takes no target"; return false; }
            effect = CardEffect.CantCast; return true;
        }
        int val = e.TryGetProperty("count", out var cEl) && cEl.TryGetInt32(out int cn) ? cn
            : e.TryGetProperty("amount", out var aEl) && aEl.TryGetInt32(out int an) ? an : 0;
        // The triple table decides the shape (node, effect target, spell targets); the cases below
        // read only parameters (count/amount/kind/...). An unlisted shape never reaches them.
        if (!DslVocabulary.SpellTripleSet.Contains((node, tgt, targets)))
        { why = $"spell effect node '{node}' with target '{tgt}'/targets '{targets}' not implemented in Phase 2"; return false; }
        switch (node)
        {
            case "draw" when val >= 1:
                effect = CardEffect.DrawCards; value = val; return true;
            case "destroy":
                effect = CardEffect.DestroyTargetCreature; targetsRequired = 1;
                targetType = tgt switch { "targetPermanent" => "permanent", "targetArtifact" => "artifact", "targetEnchantment" => "enchantment", _ => "creature" }; // 0.3.47
                return true;
            case "counter":
                effect = CardEffect.CounterTargetSpell; targetsRequired = 1; targetType = "spell"; return true;
            case "gainLife" when val >= 1:
                effect = CardEffect.GainLife; value = val; return true;
            case "damage" when val >= 1:
                effect = CardEffect.DamageAny; value = val; SpellTargetShape(tgt, out targetsRequired, out targetType, out targetPlayer); return true;
            case "loseLife" when val >= 1:
                effect = CardEffect.LoseLife; value = val; SpellTargetShape(tgt, out targetsRequired, out targetType, out targetPlayer); return true;
            case "destroyAll":
                effect = CardEffect.DestroyAll; return true;
            case "createToken":
                if (!TryTokenDef(e, cardId, oracleId, extra, out string? tid, out string? terr)) { why = terr; return false; }
                int count = e.TryGetProperty("count", out var tcEl) && tcEl.TryGetInt32(out int tcn) ? tcn : 1;
                if (count < 1) { why = "createToken needs count >= 1"; return false; }
                effect = CardEffect.CreateToken; value = count; targetPlayer = tgt; tokenId = tid; return true;
            case "addCounters" when val >= 1:
                {
                    string ckind = e.TryGetProperty("kind", out var kEl) && kEl.ValueKind == JsonValueKind.String ? kEl.GetString()! : "";
                    if (ckind == "p1p1")
                    { effect = CardEffect.AddCounters; value = val; targetsRequired = 1; targetType = "creature"; counterKind = ckind; return true; }
                    if (ckind == "poison")
                    { why = "addCounters kind 'poison' not implemented in Phase 2 (player poison is a model stub)"; return false; }
                    why = $"addCounters kind '{ckind}' unknown (kinds: p1p1, poison)"; return false;
                }
            case "moveZone":
                {
                    string dest = e.TryGetProperty("destination", out var dEl) && dEl.ValueKind == JsonValueKind.String ? dEl.GetString()! : "";
                    Zone? z = dest switch
                    {
                        "hand" => Zone.Hand,
                        "graveyard" => Zone.Graveyard,
                        "exile" => Zone.Exile,
                        "libraryTop" => Zone.Library,
                        "libraryBottom" => Zone.Library,
                        "battlefield" => Zone.Battlefield,
                        _ => null,
                    };
                    if (z == null) { why = $"moveZone destination '{dest}' unknown"; return false; }
                    effect = CardEffect.MoveZoneTo; targetsRequired = 1; targetType = "creature";
                    moveDest = z; moveToTop = dest == "libraryTop"; return true;
                }
            case "copySpell":
                {
                    string nt = e.TryGetProperty("newTargets", out var ntEl) && ntEl.ValueKind == JsonValueKind.String
                        ? ntEl.GetString()!.Trim() : "same";
                    if (!DslVocabulary.CopyNewTargetSet.Contains(nt)) { why = $"copySpell newTargets '{nt}' unknown (choose|same)"; return false; }
                    // Q4 (X-cost sources): ManaCost cannot represent X (Parse
                    // throws), so no DSL card can carry an X cost and no copy
                    // target can have one — the rule is structurally satisfied.
                    effect = CardEffect.CopySpell; targetsRequired = 1; targetType = "spell";
                    copyNewTargets = nt; return true;
                }
            case "copyPermanent":
                {
                    // Clone shape (creature spell) enters as a copy; token
                    // shape (non-creature spell, 0.2.13) creates a fresh token
                    // that enters as a copy. Same 707.2 params either way.
                    List<string>? ekw = null, ety = null;
                    if (e.TryGetProperty("except", out var exEl) && exEl.ValueKind == JsonValueKind.Object)
                    {
                        if (exEl.TryGetProperty("keywords", out var ekEl) && ekEl.ValueKind == JsonValueKind.Array)
                        {
                            ekw = new List<string>();
                            foreach (var k in ekEl.EnumerateArray())
                            {
                                if (k.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(k.GetString()))
                                { why = "copyPermanent except.keywords must be non-empty strings"; return false; }
                                string kw = k.GetString()!.Trim().ToLowerInvariant().Replace("-", "_");
                                if (!DslVocabulary.KeywordSet.Contains(kw))
                                { why = $"copyPermanent except keyword '{kw}' not implemented in Phase 2"; return false; }
                                ekw.Add(kw);
                            }
                        }
                        if (exEl.TryGetProperty("types", out var etEl) && etEl.ValueKind == JsonValueKind.Array)
                        {
                            ety = new List<string>();
                            foreach (var t in etEl.EnumerateArray())
                            {
                                if (t.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(t.GetString()))
                                { why = "copyPermanent except.types must be non-empty strings"; return false; }
                                ety.Add(t.GetString()!.Trim());
                            }
                        }
                    }
                    int plus = 0;
                    if (e.TryGetProperty("plusCounters", out var pcEl) && pcEl.ValueKind == JsonValueKind.Object)
                    {
                        string pkind = pcEl.TryGetProperty("kind", out var pkEl) && pkEl.ValueKind == JsonValueKind.String
                            ? pkEl.GetString()!.Trim() : "";
                        int pcount = pcEl.TryGetProperty("count", out var pcEl2) && pcEl2.ValueKind == JsonValueKind.Number
                            && pcEl2.TryGetInt32(out int pcn) ? pcn : 0;
                        if (pkind != "p1p1")
                        { why = $"copyPermanent plusCounters kind '{pkind}' not implemented in Phase 2 (p1p1 only)"; return false; }
                        if (pcount < 1)
                        { why = "copyPermanent plusCounters needs count >= 1"; return false; }
                        plus = pcount;
                    }
                    effect = CardEffect.CopyPermanent; targetsRequired = 1; targetType = "creature";
                    copyExceptKw = ekw; copyExceptTy = ety; copyPlus = plus; return true;
                }
            case "grantKeyword" when isSpellCard:
                {
                    // G1 (Concerted Care): one target, one or more keywords, until end of turn (611.2c; layer 6). Only keywords the
                    // engine grants (the activated grantKeyword vocabulary).
                    var kws = GrantedKeywordsOf(e);
                    if (kws.Count == 0 || kws.Any(k => !DslVocabulary.GrantableKeywords.Contains(k)))
                    { why = $"spell grantKeyword keywords '{string.Join(",", kws)}' unknown"; return false; }
                    if (e.TryGetProperty("duration", out var du) && du.GetString() != "untilEndOfTurn")
                    { why = "spell grantKeyword duration other than untilEndOfTurn not implemented"; return false; }
                    effect = CardEffect.GrantKeyword; targetsRequired = 1; targetType = tgt == "targetCreature" ? "creature" : "artifactOrCreatureYouControl"; return true;
                }
            case "pump" when isSpellCard:
                {
                    // 0.3.35 (ruling deb93ed-card-pool; 611.2c, 613.4c): "target creature gets +N/+M until end of turn": one target, fixed
                    // integers (a computed amount in a spell pump is not implemented), one resolution-created layer-7c effect.
                    if (!SpellPumpOf(e, out _, out _)) { why = "spell pump power/toughness must be integers (computed amounts not implemented in a spell)"; return false; }
                    if (e.TryGetProperty("duration", out var pdu) && pdu.GetString() != "untilEndOfTurn")
                    { why = "spell pump duration other than untilEndOfTurn not implemented"; return false; }
                    effect = CardEffect.Pump; targetsRequired = 1; targetType = "creature"; return true;
                }
            default:
                // Listed triple, but the node's parameters fail its guard (e.g. count/amount < 1).
                why = $"spell effect node '{node}' (target '{tgt}'/targets '{targets}') has invalid parameters";
                return false;
        }
    }

    /// <summary>0.3.35: a spell pump's fixed +power/+toughness (absent = 0). False when either is not an integer (a computed amount, or
    /// the reducer's placeholder for one).</summary>
    internal static bool SpellPumpOf(JsonElement e, out int power, out int toughness)
    {
        power = 0; toughness = 0;
        if (e.TryGetProperty("computedAmounts", out _)) return false;
        if (e.TryGetProperty("power", out var pe) && !pe.TryGetInt32(out power)) return false;
        if (e.TryGetProperty("toughness", out var te) && !te.TryGetInt32(out toughness)) return false;
        return true;
    }

    /// <summary>G1: a grantKeyword's keywords (`keywords`, or the single `keyword`), lower-case, in order.</summary>
    internal static List<string> GrantedKeywordsOf(JsonElement e)
    {
        var l = new List<string>();
        if (E8bLists.ProtectionFromChosen(e)) { l.Add(Keywords.ProtectionPrefix + Selectors.ChosenPrefix + "color"); return l; } // E8b (702.16a): bound as it resolves
        if (e.TryGetProperty("keywords", out var ks) && ks.ValueKind == JsonValueKind.Array)
            foreach (var k in ks.EnumerateArray()) { if (k.ValueKind == JsonValueKind.String && !l.Contains(k.GetString()!.ToLowerInvariant())) l.Add(k.GetString()!.ToLowerInvariant()); }
        else if (e.TryGetProperty("keyword", out var k1) && k1.ValueKind == JsonValueKind.String) l.Add(k1.GetString()!.ToLowerInvariant());
        return l;
    }

    /// <summary>Spell-effect target operand → loader params (damage/loseLife): a targeted shape needs one
    /// target of that type, a fixed player set (spellTriples, targets "none") is the effect's player set.</summary>
    private static void SpellTargetShape(string tgt, out int targetsRequired, out string targetType, out string? targetPlayer)
    {
        targetsRequired = 0; targetType = ""; targetPlayer = null;
        switch (tgt)
        {
            case "targetCreature": targetsRequired = 1; targetType = "creature"; break;
            case "targetAny": targetsRequired = 1; targetType = "any"; break;
            case "targetPlayer": targetsRequired = 1; targetType = "player"; break;
            case "targetOpponent": targetsRequired = 1; targetType = "opponent"; break;
            default: targetPlayer = tgt; break;
        }
    }

/// <summary>Register a loader-generated token definition (deterministic id) for createToken.</summary>
    /// <summary>D1 cleanup (ruling 4d25501): the named rejection of a pre-0.6 `createToken` `supertypes` field (cause Unimplemented).</summary>
    internal const string TokenSupertypesReason = "createToken.supertypes not implemented in Phase 2";

    /// <summary>E8a row 9: a pre-0.6 file has no artifact tokens (the v0.6+ checker gates later MINORs).</summary>
    private static bool HasArtifactToken(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Array => e.EnumerateArray().Any(HasArtifactToken),
        JsonValueKind.Object => IsArtifactToken(e) || e.EnumerateObject().Any(p => p.Name == "token" && IsArtifactToken(p.Value, true) || HasArtifactToken(p.Value)),
        _ => false,
    };
    private static bool IsArtifactToken(JsonElement e, bool body = false) => e.ValueKind == JsonValueKind.Object
        && (body || e.TryGetProperty("node", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == "createToken")
        && e.TryGetProperty("types", out var t) && t.ValueKind == JsonValueKind.Array && t.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && x.GetString()!.Trim() == "Artifact");

    private static bool TryTokenDef(JsonElement e, string cardId, string oracleId,
        List<CardDefinition> extra, out string? tokenId, out string? why)
    {
        tokenId = null; why = null;
        if (e.TryGetProperty("predefined", out var pdEl)) return TryPredefinedToken(e, pdEl, cardId, oracleId, extra, out tokenId, out why);
        string name = e.TryGetProperty("name", out var nEl) && nEl.ValueKind == JsonValueKind.String
            ? nEl.GetString()!.Trim() : "";
        if (name.Length == 0) { why = "createToken needs a 'name'"; return false; }
        var types = new List<string>();
        if (e.TryGetProperty("types", out var tEl) && tEl.ValueKind == JsonValueKind.Array)
            foreach (var t in tEl.EnumerateArray())
                if (t.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(t.GetString()))
                    types.Add(t.GetString()!.Trim());
        bool artifact = types.Count == 1 && types[0] == "Artifact"; // E8a row 9 (111.3, 208.1): a noncreature artifact token has no P/T
        if (!artifact && (types.Count != 1 || !types[0].Equals("Creature", StringComparison.OrdinalIgnoreCase)))
        { why = $"createToken types [{string.Join(", ", types)}] not implemented in Phase 2 (creature or artifact tokens only)"; return false; }
        // D1 cleanup (ruling 4d25501): token supertypes were read by nobody, so "Legendary" was a silent no-op. Named rejection
        // until legendary tokens exist as vocabulary (the v0.6+ loader already rejects the unknown field, cause Structure).
        if (e.TryGetProperty("supertypes", out _)) { why = TokenSupertypesReason; return false; }
        int? power = e.TryGetProperty("power", out var pEl) && pEl.TryGetInt32(out int pn) ? pn : null;
        int? toughness = e.TryGetProperty("toughness", out var hEl) && hEl.TryGetInt32(out int hn) ? hn : null;
        if (artifact && (power != null || toughness != null)) { why = "createToken: a noncreature token has no power or toughness"; return false; }
        if (!artifact && (power == null || toughness == null)) { why = "createToken needs integer power and toughness"; return false; }
        var subtypes = new List<string>();
        if (e.TryGetProperty("subtypes", out var sEl) && sEl.ValueKind == JsonValueKind.Array)
            foreach (var s in sEl.EnumerateArray())
                if (s.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(s.GetString()))
                    subtypes.Add(SubtypeTable.Normalize(s.GetString()!.Trim()));
        List<string>? keywords = null;
        if (e.TryGetProperty("keywords", out var kEl) && kEl.ValueKind == JsonValueKind.Array)
        {
            keywords = new List<string>();
            foreach (var k in kEl.EnumerateArray())
            {
                if (k.ValueKind != JsonValueKind.String) continue;
                string kw = k.GetString()!.Trim().ToLowerInvariant().Replace("-", "_");
                if (!DslVocabulary.KeywordSet.Contains(kw))
                { why = $"createToken keyword '{kw}' not implemented in Phase 2"; return false; }
                keywords.Add(kw);
            }
        }
        int tokN = extra.Count(d => d.Id.StartsWith(cardId + "::token::", StringComparison.Ordinal));
        string tid = $"{cardId}::token::{tokN}";
        bool own = e.TryGetProperty("abilities", out var tabEl);
        if (artifact && !own) { using var none = JsonDocument.Parse("[]"); tabEl = none.RootElement.Clone(); }
        if (own || artifact) return TryTokenWithAbilities(e, tabEl, name, power, toughness, types, subtypes, keywords, tid, oracleId + "::token::" + tokN, extra, out tokenId, out why);
        string typeLine = "Creature" + (subtypes.Count > 0 ? " — " + string.Join(" ", subtypes) : "");
        var def = new CardDefinition(tid, name, typeLine, null, power, toughness,
            $"Token — {name} {power}/{toughness}.", false, null, false,
            CardEffect.None, 0, 0, "", false, null, null, keywords, null,
            oracleId + "::token::" + tokN, true, null, null, null, null, null, false, null,
            new List<string>(types), new List<string>(subtypes), TokenColors(e));
        extra.Add(def);
        tokenId = tid;
        return true;
    }

    /// <summary>0.3.27 (v0.20, ruling 708cf4d item 3, 111.3, D59): a token whose creating effect gives it abilities. The token is a
    /// v0.6 card object (its name, types, subtypes, P/T, keywords, colour indicator and the same ability list a card has) parsed by
    /// the v0.6 loader like a predefined token (111.10, D2): one ability vocabulary, validated by the same tables. The creating card's
    /// checker already validated these abilities at its own schema version; a later MINOR only adds, so parsing at the newest accepts
    /// the same set. A token the loader can't parse rejects the createToken effect with the token's own reason.</summary>
    private static bool TryTokenWithAbilities(JsonElement e, JsonElement abilities, string name, int? power, int? toughness, List<string> types,
        List<string> subtypes, List<string>? keywords, string tid, string toid, List<CardDefinition> extra, out string? tokenId, out string? why)
    {
        tokenId = null; why = null;
        if (abilities.ValueKind != JsonValueKind.Array) { why = "createToken abilities must be an array"; return false; }
        var node = new System.Text.Json.Nodes.JsonObject
        {
            ["id"] = tid, ["oracleId"] = toid, ["name"] = name,
            ["types"] = new System.Text.Json.Nodes.JsonArray(types.Select(t => (System.Text.Json.Nodes.JsonNode?)t).ToArray()),
        };
        if (power != null) { node["power"] = power; node["toughness"] = toughness; }
        if (subtypes.Count > 0) node["subtypes"] = new System.Text.Json.Nodes.JsonArray(subtypes.Select(t => (System.Text.Json.Nodes.JsonNode?)t).ToArray());
        if (keywords is { Count: > 0 }) node["keywords"] = new System.Text.Json.Nodes.JsonArray(keywords.Select(t => (System.Text.Json.Nodes.JsonNode?)t).ToArray());
        var cols = TokenColors(e);
        if (cols.Count > 0) node["colors"] = new System.Text.Json.Nodes.JsonArray(cols.Select(t => (System.Text.Json.Nodes.JsonNode?)t).ToArray());
        node["abilities"] = (TestDLoaderAblation & DLoaderAblation.TokenAbilitiesDropped) != 0 ? new System.Text.Json.Nodes.JsonArray() // test-only ablation
            : System.Text.Json.Nodes.JsonNode.Parse(abilities.GetRawText());
        using var doc = JsonDocument.Parse(node.ToJsonString());
        var def = ParseCardV06(doc.RootElement.Clone(), new HashSet<string>(StringComparer.OrdinalIgnoreCase), extra, DslVersion.SupportedMinor);
        if (!def.Supported) { why = $"createToken token: {def.UnsupportedReason}"; return false; }
        extra.Add(def);
        tokenId = tid;
        return true;
    }

    /// <summary>D2 (0.12): createToken `colors` (R-2), the token's colors (layer 5 reads them); absent or [] = colorless.</summary>
    private static List<string> TokenColors(JsonElement e)
    {
        var l = new List<string>();
        if ((TestDLoaderAblation & DLoaderAblation.IgnoreTokenColors) != 0) return l;
        if (e.TryGetProperty("colors", out var cEl) && cEl.ValueKind == JsonValueKind.Array)
            foreach (var x in cEl.EnumerateArray()) if (x.ValueKind == JsonValueKind.String && !l.Contains(x.GetString()!)) l.Add(x.GetString()!);
        return l;
    }

    /// <summary>D2: predefined token definitions (CR 111.10), as DSL card data parsed by this loader like any card (I9: no
    /// per-card code). Treasure, 111.10a: a colorless Treasure artifact token with "{T}, Sacrifice this token: Add one mana of
    /// any color." Its ability is a mana ability (605.1a: no target, adds mana, no library move), so it never uses the stack.</summary>
    internal static readonly IReadOnlyDictionary<string, string> PredefinedTokens = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Treasure"] = "{\"name\":\"Treasure\",\"types\":[\"Artifact\"],\"subtypes\":[\"Treasure\"],\"colorIdentity\":[],"
            + "\"text\":\"{T}, Sacrifice this token: Add one mana of any color.\",\"abilities\":[{\"kind\":\"activated\","
            + "\"costs\":[{\"cost\":\"tap\"},{\"cost\":\"sacrifice\",\"selector\":{\"self\":true}}],"
            + "\"effects\":[{\"node\":\"addMana\",\"color\":\"W\",\"orColors\":[\"U\",\"B\",\"R\",\"G\"],\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]}",
    };
    /// <summary>Slice D test-only loader ablations (default off; only tests may set it, pinned by I1's IL scan).</summary>
    [Flags] internal enum DLoaderAblation { None = 0, TreasureNoSacrifice = 1, IgnoreTokenColors = 2, ColorsFromIdentity = 4, TokenAbilitiesDropped = 8 } // 0.3.22: the pre-P1 colours
    internal static DLoaderAblation TestDLoaderAblation { get; set; }
    internal const string PredefinedModifiedReason = "createToken predefined with modified or added characteristics not implemented (111.10)";

    private static bool TryPredefinedToken(JsonElement e, JsonElement pdEl, string cardId, string oracleId,
        List<CardDefinition> extra, out string? tokenId, out string? why)
    {
        tokenId = null; why = null;
        string kind = pdEl.ValueKind == JsonValueKind.String ? pdEl.GetString()! : "";
        if (!PredefinedTokens.TryGetValue(kind, out var data)) { why = $"createToken predefined '{kind}' unknown"; return false; }
        // 111.10: the creating effect may modify or add to the predefined characteristics. Not in 0.12: named rejection.
        foreach (var f in new[] { "name", "power", "toughness", "types", "subtypes", "keywords", "colors", "supertypes" })
            if (e.TryGetProperty(f, out _)) { why = PredefinedModifiedReason; return false; }
        int tokN = extra.Count(d => d.Id.StartsWith(cardId + "::token::", StringComparison.Ordinal));
        string tid = $"{cardId}::token::{tokN}";
        var node = System.Text.Json.Nodes.JsonNode.Parse(data)!.AsObject();
        node["id"] = tid; node["oracleId"] = oracleId + "::token::" + tokN;
        if ((TestDLoaderAblation & DLoaderAblation.TreasureNoSacrifice) != 0) node["abilities"]![0]!["costs"]!.AsArray().RemoveAt(1);
        using var doc = JsonDocument.Parse(node.ToJsonString());
        var def = ParseCardV06(doc.RootElement.Clone(), new HashSet<string>(StringComparer.OrdinalIgnoreCase), extra, DslVersion.SupportedMinor);
        if (!def.Supported) throw new InvalidOperationException($"predefined token '{kind}' data does not load: {def.UnsupportedReason}");
        extra.Add(def);
        tokenId = tid;
        return true;
    }

    private static bool TryStatic(JsonElement a, out StaticDef? sdef, out string why, bool v06Words = false)
    {
        sdef = null; why = "";
        string st = a.TryGetProperty("static", out var sEl) && sEl.ValueKind == JsonValueKind.String ? sEl.GetString()! : "";
        // Legacy alias (0.2.9 rename-with-compat): the v0.1 "pump" spelling is
        // accepted here — before the vocabulary lookup — validated under the
        // legacy pump rules in the switch below, and normalized to "modifyPT"
        // at emission (see the StaticDef construction at the end of this method).
        bool legacyPump = st == "pump";
        if (!legacyPump && !DslVocabulary.StaticEffectSet.Contains(st))
        {
            why = $"static effect '{st}' unknown (statics: {string.Join(", ", DslVocabulary.StaticEffects)})";
            return false;
        }
        string tgt = a.TryGetProperty("target", out var tEl) && tEl.ValueKind == JsonValueKind.String ? tEl.GetString()! : "";
        // AE: "equippedCreature" (relation host) is a v0.6-only word, for grantKeyword and modifyPT only (walkthrough §2.4).
        // 0.3.36 (v0.25): also changeTypes (Brotherhood Regalia's "is an Assassin in addition", layer 4 reads HostOf: ids only, I20/I21),
        // and "self" (Konda's Hatamoto) for the same nodes.
        bool hostWord = (tgt == "equippedCreature" || tgt == "self") && v06Words;
        if (hostWord && st is not ("grantKeyword" or "grantAbility" or "modifyPT" or "changeTypes"))
        { why = tgt == "self" ? $"static '{st}' affecting its own source not implemented" : $"static '{st}' affecting the equipped creature not implemented"; return false; }
        // 0.3.42 (v0.28, §8): a grantAbility's affected selector rides whole as the target (manifest grantAffected).
        // 0.3.45 (v0.29, §3): and a modifyPT / grantKeyword's filtered affected (manifest filteredAffected).
        bool selTarget = v06Words && st is "grantAbility" or "modifyPT" or "grantKeyword" && tgt.StartsWith("{", StringComparison.Ordinal);
        if (!hostWord && !selTarget && !DslVocabulary.StaticTargetSet.Contains(tgt))
        {
            why = (tgt == "you" || tgt == "enchantedCreature")
                ? $"static target '{tgt}' not implemented in Phase 2 (player-statics and auras need attachment; layers slice covers creature teams)"
                : $"static target '{tgt}' unknown (static targets: {string.Join(", ", DslVocabulary.StaticTargets)})";
            return false;
        }
        string dur = a.TryGetProperty("duration", out var dEl) && dEl.ValueKind == JsonValueKind.String ? dEl.GetString()! : "";
        if (!DslVocabulary.DefinedDurationSet.Contains(dur)) { why = $"static duration '{dur}' unknown"; return false; }
        if (!DslVocabulary.DurationSet.Contains(dur)) { why = $"static duration '{dur}' not implemented in Phase 2"; return false; }
        // while clause (asLongAs only; same shapes as intervening-if).
        string? whileControls = null;
        bool whileCommander = false, hasWhile = false;
        // 0.3.36 (v0.25): a reduced v0.6 static's host/turn/controls-selector condition (DslV06 Reduce), read by StaticConditionHolds.
        string? whileV06 = v06Words && a.TryGetProperty("whileV06", out var wvEl) && wvEl.ValueKind == JsonValueKind.String ? wvEl.GetString() : null;
        if (whileV06 != null) hasWhile = true;
        if (a.TryGetProperty("while", out var wEl) && wEl.ValueKind == JsonValueKind.Object)
        {
            hasWhile = true;
            string cond = wEl.TryGetProperty("condition", out var cEl) && cEl.ValueKind == JsonValueKind.String ? cEl.GetString()! : "";
            if (cond == "controlsCommander")
            {
                if (wEl.TryGetProperty("permanent", out _))
                { why = "controlsCommander takes no 'permanent' (commander is designated at game setup)"; return false; }
                whileCommander = true;
            }
            else
            {
                if (!DslVocabulary.ConditionSet.Contains(cond))
                { why = $"while condition '{cond}' unknown (conditions: {string.Join(", ", DslVocabulary.Conditions)})"; return false; }
                if (!wEl.TryGetProperty("permanent", out var ppEl) || ppEl.ValueKind != JsonValueKind.String)
                { why = "while needs a 'permanent' id (controls+permanent only until the layer engine)"; return false; }
                whileControls = ppEl.GetString();
            }
        }
        if (dur == "asLongAs" && !hasWhile) { why = "static duration 'asLongAs' needs a 'while' clause"; return false; }
        if (dur != "asLongAs" && hasWhile) { why = $"static duration '{dur}' takes no 'while' clause (asLongAs only)"; return false; }
        // Strict per-node pairing: every layer-mapped node takes exactly its own params.
        bool Has(string p) => a.TryGetProperty(p, out var e) && e.ValueKind != JsonValueKind.Null;
        int power = 0, tough = 0;
        bool hasPower = a.TryGetProperty("power", out var pEl) && pEl.ValueKind == JsonValueKind.Number && pEl.TryGetInt32(out power);
        bool hasTough = a.TryGetProperty("toughness", out var hEl) && hEl.ValueKind == JsonValueKind.Number && hEl.TryGetInt32(out tough);
        string? player = a.TryGetProperty("player", out var plEl) && plEl.ValueKind == JsonValueKind.String ? plEl.GetString() : null;
        List<string>? colors = StrListOpt(a, "colors");
        string? keyword = a.TryGetProperty("keyword", out var kEl) && kEl.ValueKind == JsonValueKind.String ? kEl.GetString() : null;
        if (keyword != null) keyword = v06Words && keyword.Contains(':') ? keyword.Trim() : keyword.Trim().ToLowerInvariant().Replace("-", "_"); // 0.3.36: canonical forms
        List<string>? addT = StrListOpt(a, "addTypes"), remT = StrListOpt(a, "removeTypes");
        List<string>? addS = StrListOpt(a, "addSubtypes")?.Select(SubtypeTable.Normalize).ToList(), remS = StrListOpt(a, "removeSubtypes")?.Select(SubtypeTable.Normalize).ToList();
        switch (st)
        {
            case "pump":
                // Legacy alias (0.2.9 rename-with-compat): validate under the legacy
                // pump rules (defaults +1/+1, symmetric only — asymmetric is modifyPT),
                // then normalize to modifyPT at emission below.
                if (!hasPower) power = 1;
                if (!hasTough) tough = 1;
                if (power != tough) { why = $"static pump deltas +{power}/+{tough} asymmetric (symmetric only until the layer engine)"; return false; }
                if (Has("keyword") || Has("colors") || Has("player") || Has("addTypes") || Has("removeTypes") || Has("addSubtypes") || Has("removeSubtypes"))
                { why = $"static effect 'pump' takes no keyword/colors/player/type params"; return false; }
                break;
            case "modifyPT":
                if (!hasPower || !hasTough) { why = "static effect 'modifyPT' needs integer power and toughness deltas"; return false; }
                if (Has("keyword") || Has("colors") || Has("player") || Has("addTypes") || Has("removeTypes") || Has("addSubtypes") || Has("removeSubtypes"))
                { why = $"static effect 'modifyPT' takes no keyword/colors/player/type params"; return false; }
                break;
            case "definePT":
            case "setPT":
                if (!hasPower || !hasTough) { why = $"static effect '{st}' needs constant integer power and toughness (functional CDA is v0.3)"; return false; }
                if (Has("keyword") || Has("colors") || Has("player") || Has("addTypes") || Has("removeTypes") || Has("addSubtypes") || Has("removeSubtypes"))
                { why = $"static effect '{st}' takes no keyword/colors/player/type params"; return false; }
                break;
            case "grantKeyword":
            case "removeKeyword":
                if (string.IsNullOrWhiteSpace(keyword)) { why = $"static effect '{st}' needs a 'keyword'"; return false; }
                if (!DslVocabulary.IsKeyword(keyword!, v06Words && st == "grantKeyword"))
                { why = $"static {st} keyword '{keyword}' unknown (keywords: {string.Join(", ", DslVocabulary.GrantableKeywords)})"; return false; }
                if (Has("power") || Has("toughness") || Has("colors") || Has("player") || Has("addTypes") || Has("removeTypes") || Has("addSubtypes") || Has("removeSubtypes"))
                { why = $"static effect '{st}' takes no power/toughness/colors/player/type params"; return false; }
                power = 0; tough = 0;
                break;
            case "grantAbility": // 0.3.36 (v0.25): the nested ability is parsed by the card loop (CardDefinition.GrantedAbilities)
                if (!v06Words || !Has("ability")) { why = "static effect 'grantAbility' needs a v0.25 'ability'"; return false; }
                if (Has("power") || Has("toughness") || Has("keyword") || Has("colors") || Has("player") || Has("addTypes") || Has("removeTypes") || Has("addSubtypes") || Has("removeSubtypes"))
                { why = "static effect 'grantAbility' takes only 'ability'"; return false; }
                power = 0; tough = 0;
                break;
            case "removeAllAbilities":
                if (Has("power") || Has("toughness") || Has("keyword") || Has("colors") || Has("player") || Has("addTypes") || Has("removeTypes") || Has("addSubtypes") || Has("removeSubtypes"))
                { why = "static effect 'removeAllAbilities' takes no params (it blanks the full effective ability list)"; return false; }
                power = 0; tough = 0;
                break;
            case "changeTypes":
                if (!NonEmpty(addT) && !NonEmpty(remT) && !NonEmpty(addS) && !NonEmpty(remS))
                { why = "static effect 'changeTypes' needs at least one of addTypes/removeTypes/addSubtypes/removeSubtypes"; return false; }
                // H1 (ruling 2b38e8b Q3): removing a basic land type is CR 305.7's "set" form (the land loses its old land types and its
                // rules-text abilities, then gains the new types' mana abilities), which no node implements yet: a named rejection.
                if (remS != null && remS.FirstOrDefault(EffectHooks.IsBasicLandType) is string blt)
                { why = $"static effect 'changeTypes' removes basic land type '{blt}': CR 305.7's set form (a land loses its old land types and rules-text abilities) not implemented"; return false; }
                if (Has("power") || Has("toughness") || Has("keyword") || Has("colors") || Has("player"))
                { why = "static effect 'changeTypes' takes no power/toughness/keyword/colors/player params"; return false; }
                power = 0; tough = 0;
                break;
            case "changeColors":
                if (!NonEmpty(colors)) { why = "static effect 'changeColors' needs a non-empty 'colors' list"; return false; }
                if (Has("power") || Has("toughness") || Has("keyword") || Has("player") || Has("addTypes") || Has("removeTypes") || Has("addSubtypes") || Has("removeSubtypes"))
                { why = "static effect 'changeColors' takes no power/toughness/keyword/player/type params"; return false; }
                power = 0; tough = 0;
                break;
            case "setController":
                if (player != "you" && player != "opponent") { why = "static effect 'setController' needs 'player': you/opponent"; return false; }
                if (Has("power") || Has("toughness") || Has("keyword") || Has("colors") || Has("addTypes") || Has("removeTypes") || Has("addSubtypes") || Has("removeSubtypes"))
                { why = "static effect 'setController' takes no power/toughness/keyword/colors/type params"; return false; }
                power = 0; tough = 0;
                break;
            default:
                why = $"static effect '{st}' unknown (statics: {string.Join(", ", DslVocabulary.StaticEffects)})";
                return false;
        }
        // 0.3.36 (v0.25, 113.6b): `zone: graveyard` (Anger); the battlefield is the default.
        string? zone = v06Words && a.TryGetProperty("zone", out var zEl) && zEl.ValueKind == JsonValueKind.String && zEl.GetString() == "graveyard" ? "graveyard" : null;
        // 0.3.45 (v0.29, §2): a modifyPT's computed amounts (the reducer's `computedAmounts`), read in layer 7c on every read.
        string? amounts = v06Words && st == "modifyPT" && a.TryGetProperty("computedAmounts", out var scm) && scm.ValueKind == JsonValueKind.Object ? scm.GetRawText() : null;
        sdef = new StaticDef(legacyPump ? "modifyPT" : st, tgt, power, tough, dur, whileControls, whileCommander,
            player, colors, keyword, addT, remT, addS, remS, whileV06, zone, Amounts: amounts);
        return true;
    }

    private static List<string>? StrListOpt(JsonElement c, string prop)
    {
        if (!c.TryGetProperty(prop, out var el) || el.ValueKind != JsonValueKind.Array) return null;
        var out_ = new List<string>();
        foreach (var e in el.EnumerateArray())
            if (e.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(e.GetString()))
                out_.Add(e.GetString()!.Trim());
        return out_;
    }

    private static bool NonEmpty(List<string>? l) => l != null && l.Count > 0;

    private static bool TryReplacement(JsonElement a, string cardId, string oracleId, bool isSpellPosition, List<CardDefinition> extra, [NotNullWhen(true)] out ReplacementDef? rdef, out string why, int dslMinor = -1)
    {
        rdef = null; why = "";
        if (!a.TryGetProperty("replaces", out var rEl) || rEl.ValueKind != JsonValueKind.Object)
        { why = $"Card '{cardId}': replacement ability missing 'replaces' (event + scope)"; return false; }
        string rev = rEl.TryGetProperty("event", out var reEl) && reEl.ValueKind == JsonValueKind.String ? reEl.GetString()! : "";
        if (!DslVocabulary.ReplacesEventSet.Contains(rev))
        { why = $"Card '{cardId}': replaces event '{rev}' unknown (events: {string.Join(", ", DslVocabulary.ReplacesEvents)})"; return false; }
        // C1 (schema 0.11): entersBattlefield and its three nodes and `unless` are their own shape (614.1c/614.1d), self only.
        string node0 = a.TryGetProperty("instead", out var i0) && i0.ValueKind == JsonValueKind.Object && i0.TryGetProperty("node", out var n0)
            && n0.ValueKind == JsonValueKind.String ? n0.GetString()! : "";
        bool entryShape = rev == DslVocabulary.EntryEvent || DslVocabulary.EntryNodeSet.Contains(node0) || a.TryGetProperty("unless", out _);
        if (entryShape)
        {
            int since = int.Parse(DslVocabulary.EntryReplacementSince.Split('.')[1]);
            if (dslMinor < since)
            { why = $"Card '{cardId}': replaces '{DslVocabulary.EntryEvent}' / instead '{node0}' / unless need schemaVersion {DslVocabulary.EntryReplacementSince} or later"; return false; }
            return TryEntryReplacement(a, rEl, rev, node0, cardId, isSpellPosition, out rdef, out why, dslMinor);
        }
        string scope = rEl.TryGetProperty("scope", out var sEl) && sEl.ValueKind == JsonValueKind.String ? sEl.GetString()! : "";
        if (!DslVocabulary.TriggerScopeSet.Contains(scope))
        { why = $"Card '{cardId}': replacement scope '{scope}' unknown (scopes: {string.Join(", ", DslVocabulary.TriggerScopes)})"; return false; }
        // Combat-only qualifier (0.2.15, schema 0.4): which damage a damage
        // replacement covers. Absent means "all" (old behavior). A combat
        // scope on a non-damage event is a dead card — reject loudly.
        string damageScope = "all";
        if (rEl.TryGetProperty("damageScope", out var dsEl) && dsEl.ValueKind == JsonValueKind.String)
            damageScope = dsEl.GetString()!;
        if (!DslVocabulary.DamageScopeSet.Contains(damageScope))
        { why = $"Card '{cardId}': replacement damageScope '{damageScope}' unknown (scopes: {string.Join(", ", DslVocabulary.DamageScopes)})"; return false; }
        if (damageScope == "combat" && rev != "damage")
        { why = $"Card '{cardId}': replacement damageScope 'combat' needs replaces damage (not '{rev}')"; return false; }
        string? fromZone = rEl.TryGetProperty("fromZone", out var fzEl) && fzEl.ValueKind == JsonValueKind.String
            ? fzEl.GetString()!.Trim().ToLowerInvariant() : null;
        string? toZone = rEl.TryGetProperty("toZone", out var tzEl) && tzEl.ValueKind == JsonValueKind.String
            ? tzEl.GetString()!.Trim().ToLowerInvariant() : null;
        foreach (var z in new[] { fromZone, toZone })
        {
            if (z != null && !ValidZoneName(z))
            { why = $"Card '{cardId}': replacement zone '{z}' unknown (zones: battlefield, graveyard, exile, hand, library, stack, command)"; return false; }
        }
        if (rev == "dies")
        {
            // Dies IS battlefield→graveyard of a creature; a contradicting filter is a dead card.
            if (fromZone != null && fromZone != "battlefield")
            { why = $"Card '{cardId}': replaces dies is battlefield→graveyard (fromZone '{fromZone}' contradicts it)"; return false; }
            if (toZone != null && toZone != "graveyard")
            { why = $"Card '{cardId}': replaces dies is battlefield→graveyard (toZone '{toZone}' contradicts it)"; return false; }
        }
        if (!a.TryGetProperty("instead", out var iEl) || iEl.ValueKind != JsonValueKind.Object)
        { why = $"Card '{cardId}': replacement ability missing 'instead'"; return false; }
        string node = iEl.TryGetProperty("node", out var nEl) && nEl.ValueKind == JsonValueKind.String ? nEl.GetString()! : "";
        if (!DslVocabulary.DefinedInsteadNodeSet.Contains(node))
        { why = $"Card '{cardId}': instead node '{node}' unknown"; return false; }
        if (!DslVocabulary.InsteadNodeSet.Contains(node))
        { why = $"Card '{cardId}': instead node '{node}' not implemented in the replacement hook slice"; return false; }
        // 0.3.42 (v0.28, D76): batch 4 nodes and fields are new in their version (I13: an older file keeps its verdict, named here).
        bool b4 = dslMinor >= DslVocabulary.Batch4Minor;
        if (DslVocabulary.InsteadNodesSince.TryGetValue(node, out var nodeSince) && !b4)
        { why = $"Card '{cardId}': instead node '{node}' needs schemaVersion {nodeSince} or later"; return false; }
        Selector? damageSource = null;
        if (rEl.TryGetProperty("source", out var srcEl))
        {
            if (!b4) { why = $"Card '{cardId}': replaces 'source' needs schemaVersion {DslVocabulary.Batch4Since} or later"; return false; }
            if (rev != "damage") { why = $"Card '{cardId}': replaces 'source' needs replaces damage (not '{rev}')"; return false; }
            damageSource = EntrySelector(srcEl, DslVocabulary.DamageSourceFields, cardId, "replaces.source", out why);
            if (damageSource == null) return false;
            if (damageSource.Of is not (null or "any")) { why = $"Card '{cardId}': replaces.source 'of' must be 'any' (a damage source is any object, 609.7)"; return false; }
        }
        bool HasI(string p) => iEl.TryGetProperty(p, out var e) && e.ValueKind != JsonValueKind.Null;
        int amount = 0;
        bool hasAmount = iEl.TryGetProperty("amount", out var amEl) && amEl.ValueKind == JsonValueKind.Number && amEl.TryGetInt32(out amount);
        // 0.3.31 (v0.24): preventDamage `amount: "all"` (615.1a); its own flag, never a big number (the log never shows a fake count).
        bool preventAll = node == "preventDamage" && iEl.TryGetProperty("amount", out var awEl) && awEl.ValueKind == JsonValueKind.String
            && DslVocabulary.PreventAmountWords.Contains(awEl.GetString(), StringComparer.Ordinal);
        int preventionMinor = int.Parse(DslVocabulary.PreventionSince.Split('.')[1]);
        string? mode = iEl.TryGetProperty("mode", out var mEl) && mEl.ValueKind == JsonValueKind.String ? mEl.GetString() : null;
        bool doubles = mode == "double";
        string? target = iEl.TryGetProperty("target", out var tEl) && tEl.ValueKind == JsonValueKind.String ? tEl.GetString() : null;
        string? dest = iEl.TryGetProperty("destination", out var dEl) && dEl.ValueKind == JsonValueKind.String
            ? dEl.GetString()!.Trim().ToLowerInvariant() : null;
        bool modeOk = DslVocabulary.ModeAllowed(node, rev, mode);
        if (node == "skip")
        {
            if (!DslVocabulary.Pairs(node, rev)) // all six events pair today: unreachable
            { why = $"Card '{cardId}': instead 'skip' pairs with replaces {string.Join("/", DslVocabulary.ReplacesEvents.Where(e => DslVocabulary.Pairs(node, e)))} only (not '{rev}')"; return false; }
            if (HasI("amount") || target != null || dest != null || !modeOk)
            { why = $"Card '{cardId}': instead 'skip' takes no amount/target/destination/mode"; return false; }
        }
        else if (node == "moveZone")
        {
            if (!DslVocabulary.Pairs(node, rev))
            { why = $"Card '{cardId}': instead 'moveZone' pairs with replaces dies/zoneChange only (not '{rev}')"; return false; }
            if (dest == null || !ValidMoveDestination(dest))
            { why = $"Card '{cardId}': instead 'moveZone' needs a 'destination' (hand, graveyard, exile, battlefield, libraryTop, libraryBottom)"; return false; }
            if (HasI("amount") || target != null || !modeOk)
            { why = $"Card '{cardId}': instead 'moveZone' takes no amount/target/mode"; return false; }
        }
        else if (node == "draw" || node == "gainLife")
        {
            // Same-kind substitution (Thought Reflection flat-draw /
            // Faithmender shapes): flat count rides InsteadAmount; gainLife
            // also takes mode=double (Rhox Faithmender: double the replaced
            // gain, no amount alongside — 0.2.14). Draw doubling is deferred.
            // Cross-kind (0.2.16): damage→draw and damage→gainLife are FIXED
            // counts (beneficiary is the entry controller, not the damaged
            // player); damage→gainLife is flat-only (doubles rejected).
            if (node == "draw" && !DslVocabulary.Pairs(node, rev))
            { why = $"Card '{cardId}': instead 'draw' pairs with replaces draw or damage only (not '{rev}')"; return false; }
            if (node == "gainLife" && !DslVocabulary.Pairs(node, rev))
            { why = $"Card '{cardId}': instead 'gainLife' pairs with replaces lifeGain or damage only (not '{rev}')"; return false; }
            if (!modeOk)
            {
                // Which old message applies, in the old check order.
                if (rev == "damage" && doubles)
                    why = $"Card '{cardId}': instead '{node}' on replaces damage takes no 'mode' (doubling is lifeGain-only)";
                else if (!doubles)
                    why = $"Card '{cardId}': instead '{node}' mode '{mode}' unknown (double)";
                else if (node != "gainLife")
                    why = $"Card '{cardId}': instead 'draw' takes no 'mode' (doubling draws is deferred)";
                else // unreachable with today's table (gainLife pairs lifeGain|damage only)
                    why = $"Card '{cardId}': instead '{node}' mode '{mode}' not available on replaces {rev}";
                return false;
            }
            if (doubles && HasI("amount"))
            { why = $"Card '{cardId}': instead 'gainLife' mode=double takes no 'amount' (doubled from the event)"; return false; }
            if (!doubles && (!hasAmount || amount < 1))
            { why = $"Card '{cardId}': instead '{node}' needs integer 'amount' >= 1 (substituted count)"; return false; }
            if (target != null || dest != null)
            { why = $"Card '{cardId}': instead '{node}' takes no target/destination"; return false; }
        }
        else if (node == "createToken")
        {
            // Cross-kind sink (0.2.16, Hullbreacher shape): replaces draw or
            // damage; fixed token count rides InsteadAmount, token definition
            // rides the nested `token` object (same validation as one-shot
            // createToken) under the entry controller. Tokens enter via
            // CreateTokens (never AppendReplaced) — TokenCreatedEvent is not
            // a routed kind, so the edge terminates by construction.
            if (!DslVocabulary.Pairs(node, rev))
            { why = $"Card '{cardId}': instead 'createToken' pairs with replaces draw or damage only (not '{rev}')"; return false; }
            if (!hasAmount || amount < 1)
            { why = $"Card '{cardId}': instead 'createToken' needs integer 'amount' >= 1 (token count)"; return false; }
            if (target != null || dest != null || !modeOk)
            { why = $"Card '{cardId}': instead 'createToken' takes no target/destination/mode"; return false; }
            if (!iEl.TryGetProperty("token", out var tokEl) || tokEl.ValueKind != JsonValueKind.Object)
            { why = $"Card '{cardId}': instead 'createToken' needs a 'token' object (name + power + toughness)"; return false; }
        }
        else if (node == "addDamage")
        {
            // 0.3.42 (v0.28, D76): "it deals that much damage plus N instead" (Torbran, 614.1a). Amount stage (616.1); the target words
            // are the fixed recipient words (eachOpponent: an opponent or a permanent an opponent controls).
            if (!hasAmount || amount < 1) { why = $"Card '{cardId}': instead 'addDamage' needs integer 'amount' >= 1"; return false; }
            if (target == null || !DslVocabulary.InsteadTargetSet.Contains(target))
            { why = $"Card '{cardId}': instead 'addDamage' needs a 'target' (fixed words: {string.Join(", ", DslVocabulary.InsteadTargets)})"; return false; }
            if (dest != null || !modeOk) { why = $"Card '{cardId}': instead 'addDamage' takes no destination/mode"; return false; }
        }
        else if (node == "lifeFloor")
        {
            // 0.3.42 (v0.28, D76, 120.4c): "damage that would reduce your life total to less than N reduces it to N instead" (Worship):
            // a change to the damage's result (the life loss), applied after the amount stage, never in a 616.1 order.
            if (!hasAmount || amount < 1) { why = $"Card '{cardId}': instead 'lifeFloor' needs integer 'amount' >= 1 (the floor)"; return false; }
            if (target != "you" || scope != "you") { why = $"Card '{cardId}': instead 'lifeFloor' needs scope 'you' and target 'you'"; return false; }
            if (dest != null || !modeOk || damageScope != "all") { why = $"Card '{cardId}': instead 'lifeFloor' takes no destination/mode/damageScope"; return false; }
        }
        else // preventDamage
        {
            if (!DslVocabulary.Pairs(node, rev))
            { why = $"Card '{cardId}': instead 'preventDamage' pairs with replaces damage only (not '{rev}')"; return false; }
            if (preventAll && dslMinor < preventionMinor)
            { why = $"Card '{cardId}': instead 'preventDamage' amount 'all' needs schemaVersion {DslVocabulary.PreventionSince} or later"; return false; }
            if (!preventAll && (!hasAmount || amount < 1))
            { why = $"Card '{cardId}': instead 'preventDamage' needs integer 'amount' >= 1 (shield size)"; return false; }
            if (target == null || !DslVocabulary.DefinedInsteadTargetSet.Contains(target))
            { why = $"Card '{cardId}': instead 'preventDamage' needs a 'target' (fixed words: {string.Join(", ", DslVocabulary.InsteadTargets)})"; return false; }
            if (!DslVocabulary.InsteadTargetSet.Contains(target))
            { why = $"Card '{cardId}': instead target '{target}' needs a chosen target (not implemented in the replacement hook slice)"; return false; }
            if (dest != null || !modeOk)
            { why = $"Card '{cardId}': instead 'preventDamage' takes no destination/mode"; return false; }
        }
        // Duration + while clause: same rules as statics.
        string dur = a.TryGetProperty("duration", out var dEl2) && dEl2.ValueKind == JsonValueKind.String ? dEl2.GetString()! : "";
        if (!DslVocabulary.DefinedDurationSet.Contains(dur)) { why = $"Card '{cardId}': replacement duration '{dur}' unknown"; return false; }
        if (!DslVocabulary.DurationSet.Contains(dur)) { why = $"Card '{cardId}': replacement duration '{dur}' not implemented in Phase 2"; return false; }
        // Spell-position rule (0.2.12): the granting spell never persists on
        // the battlefield, so whileSourceRemains has no source to track —
        // reject loudly instead of minting an instantly-dead shield.
        // Permanent-anchored abilities keep whileSourceRemains as before.
        if (isSpellPosition && dur == "whileSourceRemains") { why = $"Card '{cardId}': replacement duration 'whileSourceRemains' needs a battlefield source (not applicable at spell position; use 'untilEndOfTurn')"; return false; }
        string? whileControls = null, whileTurn = null;
        bool whileCommander = false, hasWhile = false;
        EntryCondition? whileCond = null;
        if (a.TryGetProperty("while", out var wEl) && wEl.ValueKind == JsonValueKind.Object)
        {
            hasWhile = true;
            string cond = wEl.TryGetProperty("condition", out var cEl) && cEl.ValueKind == JsonValueKind.String ? cEl.GetString()! : "";
            if (cond == "turn" && dslMinor >= preventionMinor)
            {
                // 0.3.31 (v0.24, ruling 767b7d2 change 6): "during your turn" / "during an opponent's turn", read at the event.
                foreach (var p in wEl.EnumerateObject())
                    if (p.Name is not ("condition" or "whose")) { why = $"while condition 'turn' takes no '{p.Name}' (whose only)"; return false; }
                string whose = wEl.TryGetProperty("whose", out var woEl) && woEl.ValueKind == JsonValueKind.String ? woEl.GetString()! : "";
                if (!DslVocabulary.TurnWhose.Contains(whose, StringComparer.Ordinal))
                { why = $"while condition 'turn' needs 'whose' ({string.Join(", ", DslVocabulary.TurnWhose)})"; return false; }
                if (!DslVocabulary.TurnGateEvents.Contains(rev, StringComparer.Ordinal)) { why = $"while condition 'turn' on replaces '{rev}' not implemented (damage only)"; return false; }
                whileTurn = whose;
            }
            else if (cond == "turn")
            { why = $"while condition 'turn' needs schemaVersion {DslVocabulary.PreventionSince} or later"; return false; }
            else if (cond == "controls" && wEl.TryGetProperty("selector", out var wsEl))
            {
                // 0.3.42 (v0.28): "if you control a creature" (Worship): the shared condition evaluator, read at the event (615.1).
                if (!b4) { why = $"while condition 'controls' with a 'selector' needs schemaVersion {DslVocabulary.Batch4Since} or later"; return false; }
                foreach (var p in wEl.EnumerateObject())
                    if (p.Name is not ("condition" or "selector" or "atLeast")) { why = $"while condition 'controls' takes no '{p.Name}' (selector, atLeast)"; return false; }
                var ws = EntrySelector(wsEl, DslVocabulary.ReplacementWhileSelectorFields, cardId, "while.selector", out why);
                if (ws == null) return false;
                int atLeast = wEl.TryGetProperty("atLeast", out var alEl) && alEl.ValueKind == JsonValueKind.Number && alEl.TryGetInt32(out int al) ? al : 1;
                if (atLeast < 1) { why = "while 'atLeast' must be >= 1"; return false; }
                whileCond = new EntryCondition("controls", ws with { Of = "permanent" }, atLeast);
            }
            else if (cond == "controlsCommander")
            {
                if (wEl.TryGetProperty("permanent", out _))
                { why = "controlsCommander takes no 'permanent' (commander is designated at game setup)"; return false; }
                whileCommander = true;
            }
            else
            {
                if (!DslVocabulary.ConditionSet.Contains(cond))
                { why = $"while condition '{cond}' unknown (conditions: {string.Join(", ", DslVocabulary.Conditions)})"; return false; }
                if (!wEl.TryGetProperty("permanent", out var ppEl) || ppEl.ValueKind != JsonValueKind.String)
                { why = "while needs a 'permanent' id (controls+permanent only until the layer engine)"; return false; }
                whileControls = ppEl.GetString();
            }
        }
        if (dur == "asLongAs" && !hasWhile) { why = $"Card '{cardId}': replacement duration 'asLongAs' needs a 'while' clause"; return false; }
        if (dur != "asLongAs" && hasWhile) { why = $"Card '{cardId}': replacement duration '{dur}' takes no 'while' clause (asLongAs only)"; return false; }
        string? tokenId = null;
        if (node == "createToken")
        {
            var tokEl = iEl.GetProperty("token");
            if (tokEl.TryGetProperty("predefined", out _) || tokEl.TryGetProperty("colors", out _)) // D2: one-shot createToken only (0.12)
            { why = $"Card '{cardId}': instead 'createToken' token 'predefined' / 'colors' not implemented (one-shot createToken only)"; return false; }
            if (!TryTokenDef(tokEl, cardId, oracleId, extra, out string? tid, out string? terr))
            { why = $"Card '{cardId}': instead 'createToken' token invalid ({terr})"; return false; }
            tokenId = tid;
        }
        rdef = new ReplacementDef(rev, scope, fromZone, toZone, node, node is "preventDamage" or "draw" or "gainLife" or "createToken" or "addDamage" or "lifeFloor" ? amount : 0, doubles && rev == "lifeGain",
            node is "preventDamage" or "addDamage" or "lifeFloor" ? target : null, node == "moveZone" ? dest : null,
            dur, whileControls, whileCommander, damageScope, tokenId, PreventAll: preventAll, WhileTurn: whileTurn,
            Source: damageSource, WhileCond: whileCond);
        return true;
    }

    /// <summary>C1 (ruling 5a5c02b §2): an entersBattlefield replacement, self scope only. CR 614.1c ("[this permanent] enters
    /// with ..."), 614.1d ("[this permanent] enters ..."), CR effective 2026-11-06. Every shape the tables do not list is a named
    /// rejection (I9). The modification never emits an event (I19 untouched: tokens stay a sink).</summary>
    private static bool TryEntryReplacement(JsonElement a, JsonElement rEl, string rev, string node, string cardId, bool isSpellPosition,
        [NotNullWhen(true)] out ReplacementDef? rdef, out string why, int dslMinor = -1)
    {
        rdef = null; why = "";
        if (rev != DslVocabulary.EntryEvent)
        { why = $"Card '{cardId}': instead '{node}' pairs with replaces {DslVocabulary.EntryEvent} only (not '{rev}')"; return false; }
        if (isSpellPosition)
        { why = $"Card '{cardId}': replaces {DslVocabulary.EntryEvent} needs a permanent (a spell never enters the battlefield)"; return false; }
        string scope = rEl.TryGetProperty("scope", out var sEl) && sEl.ValueKind == JsonValueKind.String ? sEl.GetString()! : "";
        bool b3 = dslMinor >= DslVocabulary.Batch3Minor; // 0.3.38 (v0.27, D71): the batch 3 entry vocabulary below is v0.27 only (I13)
        if (!DslVocabulary.EntryScopes.Contains(scope, StringComparer.Ordinal))
        { why = $"Card '{cardId}': replaces {DslVocabulary.EntryEvent} scope '{scope}' not implemented ({(b3 ? "scopes: " + string.Join(", ", DslVocabulary.EntryScopes) : "self only before DSL " + DslVocabulary.Batch3Since)})"; return false; }
        string B3Why(string what) => $"Card '{cardId}': {what} not implemented before DSL {DslVocabulary.Batch3Since}";
        if (scope == "other" && !b3) { why = B3Why($"replaces {DslVocabulary.EntryEvent} scope 'other'"); return false; }
        Selector? affected = null;
        foreach (var p in rEl.EnumerateObject())
        {
            if (p.Name is "event" or "scope") continue;
            if (p.Name == "affected" && scope == "other")
            {
                affected = EntrySelector(p.Value, DslVocabulary.EntryAffectedFields, cardId, "replaces.affected", out why);
                if (affected == null) return false;
                continue;
            }
            why = $"Card '{cardId}': replaces {DslVocabulary.EntryEvent} takes no '{p.Name}'"; return false;
        }
        if (scope == "other" && affected == null) { why = $"Card '{cardId}': replaces {DslVocabulary.EntryEvent} scope 'other' needs 'affected'"; return false; }
        if (!a.TryGetProperty("instead", out var iEl) || iEl.ValueKind != JsonValueKind.Object)
        { why = $"Card '{cardId}': replacement ability missing 'instead'"; return false; }
        if (!DslVocabulary.EntryNodeSet.Contains(node))
        { why = $"Card '{cardId}': instead '{node}' does not pair with replaces {DslVocabulary.EntryEvent} (nodes: {string.Join(", ", DslVocabulary.EntryNodes)})"; return false; }
        if (DslVocabulary.EntryBatch3Nodes.Contains(node) && !b3) { why = B3Why($"instead '{node}'"); return false; }
        if (node == Riot.Node && (dslMinor < DslVocabulary.MinorOf(Riot.Since) || scope != "other")) // D106
        { why = $"Card '{cardId}': instead '{Riot.Node}' is for other permanents (scope 'other'), from DSL {Riot.Since}; a card's own riot is the keyword"; return false; }
        if (node == Riot.Node && affected!.Token != false) // O-47: a token isn't asked as it enters, so it would silently get nothing
        { why = $"Card '{cardId}': instead '{Riot.Node}' needs 'token': false in 'affected' (a token isn't asked as it enters: O-47)"; return false; }
        if (scope == "other" && node is not ("enterTapped" or Riot.Node))
        { why = $"Card '{cardId}': replaces {DslVocabulary.EntryEvent} scope 'other' takes instead 'enterTapped' or '{Riot.Node}' only (not '{node}')"; return false; }
        int amount = 0;
        string? chooseKind = null;
        System.Collections.Immutable.ImmutableArray<string>? chooseWords = null;
        Selector? copyOf = null;
        bool copyOptional = false;
        string? namedKind = null; ComputedAmount? counted = null; // D103
        foreach (var p in iEl.EnumerateObject())
        {
            bool ok = p.Name == "node" || (node == "enterWithCounters" && p.Name is "kind" or "amount")
                || (node == "choose" && (p.Name == "choose" || p.Name == "options" && dslMinor >= DslVocabulary.MinorOf(ChosenWords.Since))) || (node == "enterAsCopy" && p.Name is "of" or "optional");
            if (!ok) { why = $"Card '{cardId}': instead '{node}' takes no '{p.Name}'"; return false; }
        }
        if (node == "enterWithCounters")
        {
            string kind = iEl.TryGetProperty("kind", out var kEl) && kEl.ValueKind == JsonValueKind.String ? kEl.GetString()! : "";
            bool d103 = dslMinor >= DslVocabulary.MinorOf(DslVocabulary.EntryCountedSince);
            if (d103 && NamedCounters.IsNamed(kind)) namedKind = kind;
            else if (!DslVocabulary.EntryCounterKinds.Contains(kind, StringComparer.Ordinal))
            { why = $"Card '{cardId}': instead 'enterWithCounters' kind '{kind}' not implemented (kinds: {string.Join(", ", DslVocabulary.EntryCounterKinds)})"; return false; }
            if (d103 && iEl.TryGetProperty("amount", out var cnEl) && cnEl.ValueKind == JsonValueKind.Object && cnEl.EnumerateObject().Count() == 2 && cnEl.TryGetProperty("kind", out var cnk) && cnk.ValueKind == JsonValueKind.String
                && cnk.GetString() == "count" && cnEl.TryGetProperty("of", out var cnOf) && AbilityShapes.YourPermanents(cnOf)) counted = ComputedAmount.FromJson(cnEl);
            else if (!iEl.TryGetProperty("amount", out var amEl) || amEl.ValueKind != JsonValueKind.Number || !amEl.TryGetInt32(out amount) || amount < 1)
            { why = $"Card '{cardId}': instead 'enterWithCounters' needs integer 'amount' >= 1 (a fixed amount; other amount kinds not implemented)"; return false; }
        }
        if (node == "choose")
        {
            chooseKind = iEl.TryGetProperty("choose", out var chEl) && chEl.ValueKind == JsonValueKind.String ? chEl.GetString()! : "";
            if (chooseKind == "word" && dslMinor >= DslVocabulary.MinorOf(ChosenWords.Since)) // D99 (607.2m)
            {
                if (ChosenWords.OptionsOf(iEl) is not { } words) { why = $"Card '{cardId}': instead 'choose' word needs 'options': two or more different words"; return false; }
                chooseWords = words;
            }
            else if (iEl.TryGetProperty("options", out _)) { why = $"Card '{cardId}': instead 'choose' choose '{chooseKind}' takes no 'options'"; return false; }
            else if (!DslVocabulary.EntryChooseKinds.Contains(chooseKind, StringComparer.Ordinal))
            { why = $"Card '{cardId}': instead 'choose' choose '{chooseKind}' not implemented (kinds: {string.Join(", ", DslVocabulary.EntryChooseKinds)})"; return false; }
        }
        if (node == "enterAsCopy")
        {
            if (!iEl.TryGetProperty("of", out var ofEl)) { why = $"Card '{cardId}': instead 'enterAsCopy' needs 'of' (a selector)"; return false; }
            copyOf = EntrySelector(ofEl, DslVocabulary.EntryCopySourceFields, cardId, "instead.of", out why);
            if (copyOf == null) return false;
            if (iEl.TryGetProperty("optional", out var opEl))
            {
                if (opEl.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) { why = $"Card '{cardId}': instead 'enterAsCopy' optional must be a boolean"; return false; }
                copyOptional = opEl.GetBoolean();
            }
        }
        Selector? revealCard = null;
        if (a.TryGetProperty("optionalCost", out var ocEl))
        {
            if (!b3) { why = B3Why("entersBattlefield 'optionalCost'"); return false; }
            if (scope != "self" || node is "choose" or "enterAsCopy")
            { why = $"Card '{cardId}': 'optionalCost' needs a self entry modification (enterTapped, enterUntapped, enterWithCounters)"; return false; }
            if (ocEl.ValueKind != JsonValueKind.Object) { why = $"Card '{cardId}': 'optionalCost' must be an object"; return false; }
            string ock = ocEl.TryGetProperty("kind", out var ockEl) && ockEl.ValueKind == JsonValueKind.String ? ockEl.GetString()! : "";
            if (!DslVocabulary.EntryOptionalCostKinds.Contains(ock, StringComparer.Ordinal))
            {
                why = DslVocabulary.EntryOptionalCostDefined.Contains(ock, StringComparer.Ordinal)
                    ? $"Card '{cardId}': optionalCost kind '{ock}' is defined but not implemented"
                    : $"Card '{cardId}': optionalCost kind '{ock}' unknown (kinds: {string.Join(", ", DslVocabulary.EntryOptionalCostDefined)})";
                return false;
            }
            foreach (var p in ocEl.EnumerateObject())
                if (p.Name is not ("kind" or "from" or "card")) { why = $"Card '{cardId}': optionalCost reveal takes no '{p.Name}'"; return false; }
            if (!ocEl.TryGetProperty("from", out var frEl) || frEl.ValueKind != JsonValueKind.String || frEl.GetString() != "hand")
            { why = $"Card '{cardId}': optionalCost reveal needs from 'hand'"; return false; }
            if (!ocEl.TryGetProperty("card", out var cEl)) { why = $"Card '{cardId}': optionalCost reveal needs 'card' (a selector)"; return false; }
            revealCard = EntrySelector(cEl, DslVocabulary.EntryRevealCardFields, cardId, "optionalCost.card", out why);
            if (revealCard == null) return false;
        }
        string dur = a.TryGetProperty("duration", out var dEl) && dEl.ValueKind == JsonValueKind.String ? dEl.GetString()! : "";
        if (!DslVocabulary.EntryDurations.Contains(dur, StringComparer.Ordinal))
        { why = $"Card '{cardId}': replaces {DslVocabulary.EntryEvent} duration '{dur}' not implemented (indefinite only)"; return false; }
        if (a.TryGetProperty("while", out _))
        { why = $"Card '{cardId}': replaces {DslVocabulary.EntryEvent} takes no 'while' (use 'unless')"; return false; }
        EntryCondition? unless = null;
        if (a.TryGetProperty("unless", out var uEl))
        {
            unless = TryEntryCondition(uEl, cardId, out why, dslMinor);
            if (unless == null) return false;
        }
        rdef = new ReplacementDef(rev, scope, null, null, node, amount, false, null, null, dur, Unless: unless,
            RevealCard: revealCard, ChooseKind: chooseKind, ChooseWords: chooseWords, CopyOf: copyOf, CopyOptional: copyOptional, Affected: affected) { CounterKind = namedKind, InsteadCount = counted };
        return true;
    }

    /// <summary>0.3.38 (v0.27, D71): a selector in an entry replacement (revealCard, entryAffected, copySource): only the named
    /// fields (the v0.27 positions' fields in DslV06Tables), with type, subtype and supertype values checked against the CR tables.</summary>
    private static Selector? EntrySelector(JsonElement sel, string[] fields, string cardId, string where, out string why)
    {
        why = "";
        if (sel.ValueKind != JsonValueKind.Object) { why = $"Card '{cardId}': {where} must be a selector object"; return null; }
        foreach (var p in sel.EnumerateObject())
            if (!fields.Contains(p.Name, StringComparer.Ordinal))
            { why = $"Card '{cardId}': {where} field '{p.Name}' not implemented (fields: {string.Join(", ", fields)})"; return null; }
        foreach (var (f, values) in new[] { ("types", DslVocabulary.CardTypeNames.ToArray()), ("notTypes", DslVocabulary.CardTypeNames.ToArray()),
            ("subtypes", SubtypeTable.All), ("anySubtypes", SubtypeTable.All), ("supertypes", DslVocabulary.Supertypes) })
        {
            if (!sel.TryGetProperty(f, out var lEl)) continue;
            if (lEl.ValueKind != JsonValueKind.Array || lEl.GetArrayLength() == 0 || lEl.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String))
            { why = $"Card '{cardId}': {where} '{f}' must be a non-empty array of strings"; return null; }
            foreach (var x in lEl.EnumerateArray())
            {
                string v = f.Contains("ubtypes") ? SubtypeTable.Normalize(x.GetString()!) : x.GetString()!;
                if (!values.Contains(v, StringComparer.Ordinal)) { why = $"Card '{cardId}': {where} {f} '{x.GetString()}' unknown"; return null; }
            }
        }
        try { return Selectors.Parse(sel); }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or InvalidOperationException) { why = $"Card '{cardId}': {where}: {ex.Message}"; return null; }
    }

    /// <summary>C1: parse an `unless` condition (DslVocabulary.EntryUnlessConditions; selector fields EntryUnlessSelectorFields).</summary>
    private static EntryCondition? TryEntryCondition(JsonElement c, string cardId, out string why, int dslMinor = -1)
    {
        why = "";
        if (c.ValueKind != JsonValueKind.Object || !c.TryGetProperty("condition", out var kEl) || kEl.ValueKind != JsonValueKind.String)
        { why = $"Card '{cardId}': 'unless' must be a condition object with a string 'condition'"; return null; }
        string kind = kEl.GetString()!;
        if (!DslVocabulary.EntryUnlessConditions.Contains(kind, StringComparer.Ordinal))
        { why = $"Card '{cardId}': unless condition '{kind}' not implemented (conditions: {string.Join(", ", DslVocabulary.EntryUnlessConditions)})"; return null; }
        if (kind == "opponents" && dslMinor < DslVocabulary.Batch3Minor) // 0.3.38: 'opponents' is v0.27 vocabulary (C1 named rejection below it)
        { why = $"Card '{cardId}': unless condition 'opponents' not implemented before DSL {DslVocabulary.Batch3Since}"; return null; }
        string[] allowed = kind == "controls" ? new[] { "condition", "selector", "atLeast" } : kind == "opponents" ? new[] { "condition", "atLeast" } : new[] { "condition", "of" };
        foreach (var p in c.EnumerateObject())
            if (!allowed.Contains(p.Name, StringComparer.Ordinal)) { why = $"Card '{cardId}': unless condition '{kind}' takes no '{p.Name}'"; return null; }
        switch (kind)
        {
            case "controls":
            {
                int atLeast = 1;
                if (c.TryGetProperty("atLeast", out var al) && (al.ValueKind != JsonValueKind.Number || !al.TryGetInt32(out atLeast) || atLeast < 1))
                { why = $"Card '{cardId}': unless controls 'atLeast' must be an integer >= 1"; return null; }
                if (!c.TryGetProperty("selector", out var sel) || sel.ValueKind != JsonValueKind.Object)
                { why = $"Card '{cardId}': unless controls needs a 'selector' object"; return null; }
                foreach (var p in sel.EnumerateObject())
                    if (!DslVocabulary.EntryUnlessSelectorFields.Contains(p.Name, StringComparer.Ordinal))
                    { why = $"Card '{cardId}': unless controls selector field '{p.Name}' not implemented (fields: {string.Join(", ", DslVocabulary.EntryUnlessSelectorFields)})"; return null; }
                string of = sel.TryGetProperty("of", out var ofEl) && ofEl.ValueKind == JsonValueKind.String ? ofEl.GetString()! : "";
                if (!DslVocabulary.EntryUnlessSelectorOf.Contains(of, StringComparer.Ordinal))
                { why = $"Card '{cardId}': unless controls selector needs of 'permanent' (not '{of}')"; return null; }
                foreach (var (f, values) in new[] { ("types", DslVocabulary.CardTypeNames.ToArray()), ("notTypes", DslVocabulary.CardTypeNames.ToArray()),
                    ("subtypes", SubtypeTable.All), ("notSubtypes", SubtypeTable.All), ("supertypes", DslVocabulary.Supertypes) })
                {
                    if (!sel.TryGetProperty(f, out var lEl)) continue;
                    if (lEl.ValueKind != JsonValueKind.Array || lEl.GetArrayLength() == 0 || lEl.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String))
                    { why = $"Card '{cardId}': unless controls selector '{f}' must be a non-empty array of strings"; return null; }
                    foreach (var x in lEl.EnumerateArray())
                    {
                        string v = f.Contains("ubtypes") ? SubtypeTable.Normalize(x.GetString()!) : x.GetString()!;
                        if (!values.Contains(v, StringComparer.Ordinal)) { why = $"Card '{cardId}': unless controls selector {f} '{x.GetString()}' unknown"; return null; }
                    }
                }
                if (sel.TryGetProperty("other", out var oEl) && oEl.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                { why = $"Card '{cardId}': unless controls selector 'other' must be a boolean"; return null; }
                return new EntryCondition("controls", Selectors.Parse(sel), atLeast);
            }
            case "opponents": // 0.3.38 (§2.2): "unless you have two or more opponents"
            {
                if (!c.TryGetProperty("atLeast", out var oal) || oal.ValueKind != JsonValueKind.Number || !oal.TryGetInt32(out int on) || on < 1)
                { why = $"Card '{cardId}': unless opponents needs an integer 'atLeast' >= 1"; return null; }
                return new EntryCondition("opponents", AtLeast: on);
            }
            case "any":
            {
                if (!c.TryGetProperty("of", out var arr) || arr.ValueKind != JsonValueKind.Array || arr.GetArrayLength() < 2)
                { why = $"Card '{cardId}': unless any needs 'of': an array of at least two conditions"; return null; }
                var list = new List<EntryCondition>();
                foreach (var x in arr.EnumerateArray()) { var sub = TryEntryCondition(x, cardId, out why, dslMinor); if (sub == null) return null; list.Add(sub); }
                return new EntryCondition("any", Of: list);
            }
            default: // not
            {
                if (!c.TryGetProperty("of", out var x) || x.ValueKind != JsonValueKind.Object)
                { why = $"Card '{cardId}': unless not needs 'of': one condition object"; return null; }
                var sub = TryEntryCondition(x, cardId, out why, dslMinor);
                return sub == null ? null : new EntryCondition("not", Of: new List<EntryCondition> { sub });
            }
        }
    }

    private static bool ValidZoneName(string z)
        => z is "battlefield" or "graveyard" or "exile" or "hand" or "library" or "stack" or "command";

    // Note: destination words are lowercased at parse; librarytop = put on top.
    private static bool ValidMoveDestination(string d)
        => d is "hand" or "graveyard" or "exile" or "battlefield" or "librarytop" or "librarybottom";

    private static bool TryWard(JsonElement a, out ManaCost? cost, out string why)
    {
        cost = null; why = "";
        if (!a.TryGetProperty("costs", out var costs) || costs.ValueKind != JsonValueKind.Array || costs.GetArrayLength() != 1)
        { why = "ward costs other than a single mana amount not implemented in Phase 2"; return false; }
        var co = costs[0];
        string k = co.TryGetProperty("cost", out var kEl) && kEl.ValueKind == JsonValueKind.String ? kEl.GetString()! : "";
        string amt = co.TryGetProperty("amount", out var aEl) && aEl.ValueKind == JsonValueKind.String ? aEl.GetString()! : "";
        if (!DslVocabulary.CostSet.Contains(k))
        { why = $"ward cost '{k}' unknown (costs: {string.Join(", ", DslVocabulary.Costs)})"; return false; }
        if (!DslVocabulary.WardCostKinds.Contains(k) || string.IsNullOrWhiteSpace(amt))
        { why = "ward costs other than a single mana amount not implemented in Phase 2"; return false; }
        try { cost = ManaCost.Parse(amt); }
        catch (Exception ex) { why = $"bad ward amount: {ex.Message}"; return false; }
        if (cost.HasPhyrexian) { why = "Phyrexian mana symbol in a ward cost not implemented (107.4f, O-45)"; return false; }
        return true;
    }
}
