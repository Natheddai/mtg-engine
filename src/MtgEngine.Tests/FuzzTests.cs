using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// 1,000 seeded random-action games: no illegal state, no exception (acceptance criteria).

namespace MtgEngine.Tests;

public static partial class FuzzTests
{
    /// <summary>True when an event with this Seq is in the log. Seq is strictly ascending by position (I16)
    /// but NOT contiguous: a replaced-away event consumes a Seq without a log entry, so Seq != index.</summary>
    public static bool LogHasSeq(IReadOnlyList<GameEvent> log, int seq)
    {
        int lo = 0, hi = log.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int v = log[mid].Seq;
            if (v == seq) return true;
            if (v < seq) lo = mid + 1; else hi = mid - 1;
        }
        return false;
    }


    /// <summary>The 11 seeds the example pool broke (0.2.18 fuzz findings 1-3), run by name so a regression
    /// names its seed even if the pool or seed range changes. 1,330,377,439,507,985: spell tail ran twice;
    /// 397,745,849,765: stale BlockerOrders after a player left; 600: Seq-vs-index check.</summary>
    [MtgTest]
    public static void Test_Fuzz_RegressionSeeds_ExamplePool()
    {
        if (ExamplePool() == null) throw new SkipException("contract/examples not on disk");
        foreach (ulong seed in new ulong[] { 1, 330, 377, 439, 507, 985, 397, 745, 849, 765, 600 })
            RunOneManaAwareSeed(seed);
    }

    public const int LogCap = 20000;
    /// <summary>0.3.32: called with each finished game (the `fuzz-digest` command). Null in the suite.</summary>
    internal static Action<ulong, GameEngine>? OnGameEnd;
    /// <summary>0.3.41: called at each DeclareBlockersRequest the fuzz agent answers, before it answers (test-only; null in the suite).</summary>
    internal static Action<GameEngine, DeclareBlockersRequest>? OnBlockersRequest;
    /// <summary>0.3.32: called at each decision of RunOneManaAwareSeed's loop, before the bot answers (PlayerSurfaceTests). Null in the suite.</summary>
    internal static Action<ulong, GameEngine>? OnStep;
    /// <summary>Per-run reach: number of games that hit each commit-path feature the fuzz
    /// must exercise (0.2.18 slice A). Pause = AppendReplaced with ≥2 candidates (616.1).</summary>
    public sealed class Reach
    {
        public readonly Dictionary<string, int> ShapesPlayed = new(StringComparer.Ordinal); // 0.3.55
        /// <summary>0.3.56 (review b87e790, F2): casts, and abilities used: a trigger put on the stack, an activation that uses it, or a spell that resolved.</summary>
        public readonly Dictionary<string, int> ShapesCast = new(StringComparer.Ordinal), ShapesUsed = new(StringComparer.Ordinal), ShapesFree = new(StringComparer.Ordinal); // ShapesFree (E9a): equips made for {0} by this permanent's leave
        public int Games, Actions, Pause, Resume, Copy, Token, LayerStatic, ExamplePlayed, AbilityActivated, AbilityResolved, AbilityFizzled, ActivationPaused, ManaAbilityGeneric, LockedEffect, Attached, Sba704_5n, Watcher, OneOrMore, AttackWatcher, DamageWatcher, Stolen, EnterMod, EnterModPaused, TwoTypeLandMana, SearchAnswered, CostReduced, CostIncreased, CostCounted, AbilityCostReduced, OptionalYes, OptionalNo, WardPaid, WardCountered, DiceRolled, RollTrigger;
        public int ConvokeCasts, ConvokeMixed, PathScries; // D97
        public int FreeMade, FreeDeclined, FreeTakenBack, FreeExtraCost; // D100: free casts during a resolution: made, declined, taken back, made with an additional cost paid
        public int XPaid, XPaidZero, XDeclined, BannerMoved, BannerCounted; // D103: an {X} paid as an ability resolves (more than 0; 0) or declined; Konda's Banner attached; Banner of Kinship entered with counters
        public int RiotCounters, RiotHaste, Trained, MaulerTriggers, KeptFromCounter; // D106: riot answered with the counter and with haste, creatures trained by Sensei, triggers of Taurean Mauler, creature spells a counterspell didn't counter
        public int BecamePrepared, PreparedCast, PreparedUnused, RelicTokens; // D119: permanents that became prepared, prepare spells cast from exile, copies that ceased because their permanent left, tokens made by Restore Relic
        public int ChapterOne, ChapterTwo, ChapterThree, ChapterFour, SagasSacrificed, TaxedAttacks, WalkersCast, LoyaltyUp, LoyaltyZero, LoyaltyDown, WalkersAttacked, WalkerCombatDamage, WalkerOtherDamage, WalkersGoneByDamage, WalkersGoneByCost, OwnersReturns, KeptEach, NoTargets, EachChose, EachDeclined, ClassLevel2, ClassLevel3, DiceIgnored, PutBeneath, TopCast, TopExiled, CardsHidden, HiddenCast, HiddenLand, MonarchMade, MonarchMoved, MonarchDrew, FinalityExiled, SmallFromGraveyard, SneakPaid, SneakedIn, LeftBehindExiled, TriggersCopied, TargetsChanged, RolledCopies, AttackersBarred, OwnMustAttack; // D117: Chaos Dragon kept from a player; a creature that had to attack by its own ability, never goaded. D107: planeswalkers cast, loyalty abilities by their cost, attacks declared at one, damage dealt to one, 0 loyalty after damage and after a cost; D108: returns at an owner's end step, one creature kept for a player, "up to one" of none, "each player may choose" and declined
        public int Goaded, ForcedAttacks, WithheldDamage, UnblockedDeclined, AxesAttached, EquippedStrikes; // D105: creatures goaded, declarations in which one had to attack, "you may" of Dwarven Vigilantes taken and declined, Dáin's Axes attached by him, his attack giving double strike
        public int HelmCopies, CadricCopies, CadricDeclined, MadeSacrificed; // D104: tokens Helm of the Host and Cadric made, payments declined, tokens sacrificed at an end step
        public int ExileLands, ExileSpells, ExileEnded, SiegeKhans, SiegeDragons, HawkDamage; // D99: lands played and spells cast from exile, permissions that ran out, each Siege word chosen and its ability on the stack, Dragonhawk damage for two or more cards
        public int AuraEntered, Sba704_5m, AuraAsked; // D98: Auras that entered attached; 704.5m; Auras whose owner was asked as they came back
        public List<ulong> CappedSeeds = new();
        public const int MaxCapped = 10; // stated bound: 2x the measured 5 (seeds 317,338,407,448,690)
        public override string ToString() =>
            $"FUZZ-REACH becamePrepared={BecamePrepared} preparedCast={PreparedCast} preparedUnused={PreparedUnused} relicTokens={RelicTokens} chapterOne={ChapterOne} chapterTwo={ChapterTwo} chapterThree={ChapterThree} chapterFour={ChapterFour} sagasSacrificed={SagasSacrificed} taxedAttacks={TaxedAttacks} attackersBarred={AttackersBarred} ownMustAttack={OwnMustAttack} monarchMade={MonarchMade} monarchMoved={MonarchMoved} monarchDrew={MonarchDrew} finalityExiled={FinalityExiled} smallFromGraveyard={SmallFromGraveyard} sneakPaid={SneakPaid} sneakedIn={SneakedIn} leftBehindExiled={LeftBehindExiled} triggersCopied={TriggersCopied} targetsChanged={TargetsChanged} rolledCopies={RolledCopies} topCast={TopCast} topExiled={TopExiled} cardsHidden={CardsHidden} hiddenCast={HiddenCast} hiddenLand={HiddenLand} classLevel2={ClassLevel2} classLevel3={ClassLevel3} diceIgnored={DiceIgnored} putBeneath={PutBeneath} walkersCast={WalkersCast} loyaltyUp={LoyaltyUp} loyaltyZero={LoyaltyZero} loyaltyDown={LoyaltyDown} walkersAttacked={WalkersAttacked} walkerCombatDamage={WalkerCombatDamage} walkerOtherDamage={WalkerOtherDamage} walkersGoneByDamage={WalkersGoneByDamage} walkersGoneByCost={WalkersGoneByCost} ownersReturns={OwnersReturns} keptEach={KeptEach} upToOneNone={NoTargets} eachPlayerChose={EachChose} eachPlayerDeclined={EachDeclined} riotCounters={RiotCounters} riotHaste={RiotHaste} trained={Trained} maulerTriggers={MaulerTriggers} keptFromCounter={KeptFromCounter} goaded={Goaded} forcedAttacks={ForcedAttacks} withheldDamage={WithheldDamage} unblockedDeclined={UnblockedDeclined} axesAttached={AxesAttached} equippedStrikes={EquippedStrikes} helmCopies={HelmCopies} cadricCopies={CadricCopies} cadricDeclined={CadricDeclined} madeSacrificed={MadeSacrificed} xPaid={XPaid} xPaidZero={XPaidZero} xDeclined={XDeclined} kondaAttached={BannerMoved} kinshipCounted={BannerCounted} freeMade={FreeMade} freeDeclined={FreeDeclined} freeTakenBack={FreeTakenBack} freeExtraCost={FreeExtraCost} exileLands={ExileLands} exileSpells={ExileSpells} exileEnded={ExileEnded} khans={SiegeKhans} dragons={SiegeDragons} hawkDamage={HawkDamage} aura={AuraEntered} sba704.5m={Sba704_5m} auraAsked={AuraAsked} convoke={ConvokeCasts} convokeAndMana={ConvokeMixed} pathScries={PathScries} capped={CappedSeeds.Count}[{string.Join(",", CappedSeeds)}] games={Games} appendReplaced>=2cand={Pause} pausedResume={Resume} copy={Copy} token={Token} layerStatic={LayerStatic} exampleCardCast={ExamplePlayed} abilityActivated={AbilityActivated} abilityResolved={AbilityResolved} abilityFizzled={AbilityFizzled} activationPaused={ActivationPaused} manaAbilityGeneric={ManaAbilityGeneric} lockedEffect={LockedEffect} attached={Attached} sba704_5n={Sba704_5n} watcher={Watcher} oneOrMore={OneOrMore} attackWatcher={AttackWatcher} damageWatcher={DamageWatcher} stolen={Stolen} enterMod={EnterMod} enterModPaused={EnterModPaused} twoTypeLandMana={TwoTypeLandMana} searchAnswered={SearchAnswered} costReduced={CostReduced} costIncreased={CostIncreased} costCounted={CostCounted} abilityCostReduced={AbilityCostReduced} optionalYes={OptionalYes} optionalNo={OptionalNo} diceRolled={DiceRolled} rollTrigger={RollTrigger} wardPaid={WardPaid} wardCountered={WardCountered}";
    }

    private static (CardDatabase db, string[] exampleIds, int skipped)? _pool;
    /// <summary>Base cards + every supported, commander-free card in contract/examples,
    /// overlaid like InvariantTests/CopyTests.Overlay (base ids are kept: plains etc.).
    /// Null when contract/examples is not on disk.</summary>
    public static (CardDatabase db, string[] exampleIds, int skipped)? ExamplePool()
    {
        if (_pool != null) return _pool;
        string? root = HardeningTests.FindRepoRoot();
        if (root == null) return null;
        string dir = System.IO.Path.Combine(root, "contract", "examples");
        if (!System.IO.Directory.Exists(dir)) return null;
        var merged = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TestHelpers.Cards().All) merged[d.Id] = d;
        foreach (var d in BCards.Load()) merged[d.Id] = d; // 0.3.1: slice B1 test-side cards (contract/examples stays frozen)
        foreach (var d in AeEquipmentTests.Load()) merged[d.Id] = d; // 0.3.5: slice AE test-side artifacts and Equipment
        foreach (var d in PerchanceTriggerTests.FuzzLoad()) merged[d.Id] = d; // 0.3.7: slice E1 watcher cards (generic costs)
        foreach (var d in PerchanceTriggerTests.E2FuzzLoad()) merged[d.Id] = d; // 0.3.8: slice E2 attack/combat-damage watchers
        foreach (var d in C1Tests.FuzzLoad()) merged[d.Id] = d; // 0.3.10: slice C1 entry replacements
        foreach (var d in HTests.FuzzLoad()) merged[d.Id] = d; // 0.3.15: slice H1 two-type land (Plateau)
        foreach (var d in ITests.FuzzLoad()) merged[d.Id] = d; // 0.3.16: slice I search cards
        foreach (var d in CostModifierTests.Db().All.Where(d => d.Id is "pearl_medallion" or "defense_grid" or "sphere_of_resistance")) merged[d.Id] = d; // 0.3.21: cost modifiers
        foreach (var d in CostModifierPart2Tests.Db().All.Where(d => d.Id is "dwarven_mauler" or "t_sword" or "t_rally")) merged[d.Id] = d; // 0.3.22: part 2
        foreach (var d in CommandZoneTests.Load()) merged[d.Id] = d; // 0.3.23: command-zone arm (its own seeds; the 1000 never draw these)
        foreach (var d in OptionalEffectTests.FuzzLoad()) merged[d.Id] = d; // 0.3.29: "you may" (a triggered and an activated one)
        foreach (var d in DiceTests.FuzzLoad()) merged[d.Id] = d; // 0.3.30: dice (a die, a Vrondiss, a watcher, a roller)
        foreach (var d in MultiTypeTests.FuzzLoad()) merged[d.Id] = d; // 0.3.33: one card of each multi-type combination
        foreach (var d in B1GrantTests.Db().All.Where(d => Batch1FuzzIds.Contains(d.Id))) merged[d.Id] = d; // 0.3.36: card batch 1
        foreach (var d in B2TriggerTests.Db().All.Where(d => Batch2FuzzIds.Contains(d.Id))) merged[d.Id] = d; // 0.3.37: card batch 2
        foreach (var d in B3FacesTests.Db().All.Where(d => Batch3FuzzIds.Concat(Batch3SeatIds).Contains(d.Id.Split("::")[0]))) merged[d.Id] = d; // 0.3.38: batch 3 (and back faces)
        foreach (var d in Batch4Pool()) merged[d.Id] = d; // 0.3.42: card batch 4
        foreach (var d in DslLoader.LoadFromJson(E9aPartnerCards).All) merged.Add(d.Id, d.Supported ? d : throw new Exception(d.UnsupportedReason)); // 0.3.57
        foreach (var d in OwnDefinitions()) merged.Add(d.Id, d); // D105
        foreach (var d in ShapePool()) merged.Add(d.Id, d); // 0.3.55: the shape cards of batches 5, 6, E7a, E7b, E8a
        var ids = new List<string>();
        int skipped = 0;
        foreach (var f in System.IO.Directory.GetFiles(dir, "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            try
            {
                foreach (var d in DslLoader.LoadFromJson(System.IO.File.ReadAllText(f)).All)
                {
                    bool cmdr = (d.Triggers ?? Enumerable.Empty<TriggerDef>()).Any(t => t.RequiresCommander)
                        || (d.Statics ?? Enumerable.Empty<StaticDef>()).Any(x => x.WhileRequiresCommander)
                        || (d.Replacements ?? Enumerable.Empty<ReplacementDef>()).Any(r => r.WhileRequiresCommander);
                    if (!d.Supported || cmdr) { skipped++; continue; }
                    if (merged.ContainsKey(d.Id)) { skipped++; continue; }
                    merged[d.Id] = d;
                    ids.Add(d.Id);
                }
            }
            catch { skipped++; }
        }
        _pool = (new CardDatabase(merged.Values), ids.ToArray(), skipped);
        return _pool;
    }
    /// <summary>Test-only observer: sees every engine handed to ValidateState (A2 order gate collects scenario engines).</summary>
    public static Action<GameEngine>? ValidateStateObserver;

    /// <summary>CZ (0.3.23, walkthrough §7): each commander key is held by at most one live object, only by a card object (never a
    /// token, a token copy or a spell copy; a commander under a copy effect keeps it, ruling 4a1c595 change 1); command-zone
    /// objects all have keys and exist only in command-zone mode; the tax counts equal the logged command-zone casts; the damage
    /// records equal the logged keyed damage; a key is only on combat damage; a decline flag only in a graveyard or exile.</summary>
    internal static void ValidateCommanders(GameEngine eng)
    {
        var s = eng.State;
        var keyed = s.Objects.Values.Where(o => o.CommanderKey != null).ToList();
        if (!s.CommandZoneMode && (keyed.Count > 0 || s.Command.Length > 0)) throw new Exception("CZ: commander objects outside command-zone mode.");
        if (!s.CommandZoneMode) return;
        foreach (var g in keyed.GroupBy(o => o.CommanderKey!.Value)) if (g.Count() > 1) throw new Exception($"CZ: key {g.Key} on {g.Count()} live objects.");
        foreach (var o in keyed)
        {
            if (o.IsToken || o.IsCopy) throw new Exception($"CZ: key {o.CommanderKey} on a token or spell copy {o.Id}.");
            if (o.CommanderReturnDeclined && o.Zone is not (Zone.Graveyard or Zone.Exile)) throw new Exception($"CZ: decline flag on {o.Id} in {o.Zone}.");
        }
        foreach (var id in s.Command) if (s.Objects[id].CommanderKey == null) throw new Exception($"CZ: {id} in the command zone without a key.");
        // Part B (0.3.24, 903.9b): a pending 903.9b answer is its owner's, about a live commander card; each applied 903.9b fact
        // belongs to a move of a commander card into the command zone.
        if (eng.Pending is CommanderZoneChoiceRequest { Rule: "903.9b" } q
            && (!s.Objects.TryGetValue(q.ObjectId, out var qo) || qo.CommanderKey == null || qo.OwnerIndex != q.PlayerIndex || eng.StagedReplacement == null))
            throw new Exception($"CZ: 903.9b request {q.RequestId} is not its commander's owner's (or nothing is staged).");
        var bySeq = eng.Log.ToDictionary(e => e.Seq);
        foreach (var a in eng.Log.OfType<ReplacementAppliedEvent>().Where(a => a.Kind == ReplacementEngine.CommanderReturnKind))
            if (!bySeq.TryGetValue(a.TargetEventSeq, out var te) || te is not ObjectMovedZoneEvent { NewObject: { Zone: Zone.Command, CommanderKey: not null } })
                throw new Exception($"CZ: 903.9b fact at Seq {a.Seq} without a commander move into the command zone.");
        var casts = eng.Log.OfType<SpellCastEvent>().Where(e => e.FromCommandZone).GroupBy(e => e.Controller).ToDictionary(g => g.Key, g => g.Count());
        var dmg = new Dictionary<(int Player, int Key), int>(); // each commander's total is held at the ceiling (D120)
        foreach (var d in eng.Log.OfType<DamageDealtEvent>())
        {
            if (d.CommanderKey == null) continue;
            if (!d.IsCombat) throw new Exception($"CZ: commander key on non-combat damage (Seq {d.Seq}).");
            if (d.RecipientPlayerIndex is int rp && d.Amount > 0) dmg[(rp, d.CommanderKey.Value)] = Numbers.Add(dmg.GetValueOrDefault((rp, d.CommanderKey.Value)), d.Amount);
        }
        foreach (var pl in s.Players)
        {
            if ((pl.CommanderCasts?.Sum(c => c.Casts) ?? 0) != casts.GetValueOrDefault(pl.Index)) throw new Exception($"CZ: p{pl.Index} tax counts differ from the logged casts.");
            if ((pl.CommanderDamage?.Sum(c => (long)c.Amount) ?? 0) != dmg.Where(d => d.Key.Player == pl.Index).Sum(d => (long)d.Value)) throw new Exception($"CZ: p{pl.Index} commander damage differs from the logged damage.");
        }
    }

    /// <summary>D121: no line of a triggered ability holds a word of the log, and nothing listed as having no target is on offer (both read as the player asked now reads them).</summary>
    private static void PlayerFactsHold(GameEngine eng)
    {
        if (eng.Pending is not PriorityActionRequest pr) return;
        if (eng.State.Stack.Any(i => i.Kind == StackItemKind.TriggeredAbility))
            foreach (var i in eng.State.Stack.Where(i => i.Kind == StackItemKind.TriggeredAbility))
                if (eng.StackLines(pr.PlayerIndex)[i.StackId] is var line && TriggerLineTests.Internal(line) is { } word) throw new Exception($"the line of {i.TriggerName} says '{word}': {line}");
        if (eng.State.Stack.IsEmpty && eng.NoTargetsFor(pr.PlayerIndex) is { } none)
            foreach (var n in none)
                if (n.Reason.Length < 20 || pr.Available.Any(a => a.CardObjectId == n.ObjectId && a.DefinitionId == n.DefinitionId && (a.Type == PriorityActionType.ActivateAbility ? a.AbilityIndex : (int?)null) == n.AbilityIndex && a.Type != PriorityActionType.PlayLand && a.Type != PriorityActionType.ActivateManaAbility))
                    throw new Exception($"'{n.Reason}' for {n.DefinitionId}, which is on offer");
    }

    public static void ValidateState(GameEngine eng)
    {
        ValidateStateObserver?.Invoke(eng);
        var s = eng.State;
        if (s.Monarch is int crowned && !s.IsGameOver && !s.Players[crowned].IsAlive) throw new Exception($"the monarch, player {crowned}, has left the game (726.4)."); // D112
        // Every referenced object exists; zones disjoint; pools non-negative.
        var seen = new HashSet<int>();
        void check(IEnumerable<int> ids, string zone)
        {
            foreach (var id in ids)
            {
                if (!s.Objects.TryGetValue(id, out var o))
                    throw new Exception($"Zone {zone} references missing object {id}.");
                if (!seen.Add(id)) throw new Exception($"Object {id} in two zones.");
                if (o.Id != id) throw new Exception($"Key/id mismatch {id}.");
            }
        }
        foreach (var p in s.Players)
        {
            check(p.Library, $"P{p.Index}.Library");
            check(p.Hand, $"P{p.Index}.Hand");
            check(p.Graveyard, $"P{p.Index}.Grave");
            if (p.Mana.Total < 0) throw new Exception("Negative mana.");
            if (p.Mana.White < 0 || p.Mana.Blue < 0 || p.Mana.Black < 0 || p.Mana.Red < 0 || p.Mana.Green < 0 || p.Mana.Colorless < 0)
                throw new Exception("Negative mana pile.");
        }
        ValidateCommanders(eng);
        // 0.3.40 (D75, ruling d4d8d32-treasure-cancel item 5 guard): no payment step anyone can't pay; Cancelable exactly when staged.
        if (eng.PaymentGuardForTest() is string guard) throw new Exception($"Payment guard: {guard}.");
        // AE (I20, walkthrough §3): attachment state. AttachedTo only on battlefield objects, naming an id that was issued; the
        // attach timestamp is a logged Seq; nothing is attached to itself. (Legality is the SBA's job, 704.5n, not checked here.)
        int lastSeq = eng.Log.Count > 0 ? eng.Log[eng.Log.Count - 1].Seq : 0;
        foreach (var o in s.Objects.Values)
        {
            if (o.AttachedTo == null) { if (o.AttachTimestamp != 0 && o.Zone != Zone.Battlefield) throw new Exception($"Object {o.Id} off the battlefield keeps an attach timestamp."); continue; }
            if (o.Zone != Zone.Battlefield) throw new Exception($"Object {o.Id} in {o.Zone} is attached (400.7: a moved object is new).");
            if (o.AttachedTo.Type == TargetType.Permanent && o.AttachedTo.Id >= s.NextObjectId) throw new Exception($"Object {o.Id} attached to never-issued id {o.AttachedTo.Id}.");
            if (o.AttachTimestamp <= 0 || o.AttachTimestamp > lastSeq) throw new Exception($"Object {o.Id} attach timestamp {o.AttachTimestamp} is not a logged Seq.");
            if (EffectHooks.HostOf(o, s)?.Id == o.Id) throw new Exception($"Object {o.Id} is attached to itself (301.5c).");
        }
        // D98 (303.4c, 704.5m): whenever a player has priority, every Aura on the battlefield enchants something it may enchant.
        if (eng.Pending is PriorityActionRequest)
            foreach (var id in s.Battlefield)
                if (s.Objects.TryGetValue(id, out var au) && EffectHooks.TryEffectiveDef(au, s, eng.Cards, out var aud) && Auras.IsAura(aud)
                    && !(EffectHooks.HostOf(au, s) is { } on && Auras.LegalHost(id, aud!, EffectHooks.EffectiveColors(au, s, eng.Cards), EffectHooks.DerivedController(au, s, eng.Cards), on, s, eng.Cards)))
                    throw new Exception($"Aura {id} ({aud!.Name}) is on the battlefield with nothing legal enchanted while a player has priority (704.5m).");
        // D107 (120.3c, 120.3e, 704.5i, 508.1b): only a creature is marked with damage; no planeswalker with 0 loyalty while a player has priority; an attacked planeswalker is one of an opponent's.
        foreach (var id in s.Battlefield)
            if (s.Objects.TryGetValue(id, out var pw) && Planeswalkers.Is(pw, s, eng.Cards))
            {
                if (eng.Pending is PriorityActionRequest && Planeswalkers.LoyaltyOf(pw) <= 0) throw new Exception($"Planeswalker {id} has no loyalty while a player has priority (704.5i).");
                if (pw.Damage != 0 && !EffectHooks.IsCreatureDerived(pw, s, eng.Cards) && Planeswalkers.Test == 0) throw new Exception($"Planeswalker {id} isn't a creature and is marked with {pw.Damage} damage (120.3e).");
            }
        if (s.Combat is { } fight && eng.Pending is PriorityActionRequest)
            foreach (var at in fight.Attackers)
                if (at.PlaneswalkerId is int aw && !fight.RemovedFromCombat.Contains(aw) && s.Objects.TryGetValue(aw, out var ao) && ao.Zone == Zone.Battlefield && Planeswalkers.Test == 0
                    && (!Planeswalkers.Is(ao, s, eng.Cards) || EffectHooks.DerivedController(ao, s, eng.Cards) != at.DefenderPlayerIndex)) throw new Exception($"Attacker {at.AttackerId} attacks {aw}, which is not player {at.DefenderPlayerIndex}'s planeswalker (506.4).");
        // Battlefield / stack objects.
        foreach (var id in s.Battlefield)
        {
            if (!s.Objects.TryGetValue(id, out var o)) throw new Exception($"Battlefield missing {id}.");
            if (o.Zone != Zone.Battlefield) throw new Exception($"Battlefield object {id} has zone {o.Zone}.");
            if (!seen.Add(id)) throw new Exception($"Object {id} in two zones.");
        }
        foreach (var id in s.Exile)
        {
            if (!s.Objects.TryGetValue(id, out var o)) throw new Exception($"Exile references missing {id}.");
            if (o.Zone != Zone.Exile) throw new Exception($"Exile object {id} has zone {o.Zone}.");
            if (!seen.Add(id)) throw new Exception($"Object {id} in two zones.");
            if (o.IsCopy && s.Battlefield.Count(x => s.Objects[x].Prepared == id) != 1) throw new Exception($"Prepare spell's copy {id} in exile isn't named by exactly one prepared permanent (723.3c)."); // D119
        }
        foreach (var o in s.Objects.Values) // D119 (723.3a, 723.3c): only a permanent is prepared, and its copy waits in exile
            if (o.Prepared != 0 && (o.Zone != Zone.Battlefield || !s.Exile.Contains(o.Prepared) || !s.Objects[o.Prepared].IsCopy)) throw new Exception($"Object {o.Id} is prepared, but no copy {o.Prepared} waits in exile.");
        foreach (var id in s.Command)
        {
            if (!s.Objects.TryGetValue(id, out var o)) throw new Exception($"Command references missing {id}.");
            if (o.Zone != Zone.Command) throw new Exception($"Command object {id} has zone {o.Zone}.");
            if (!seen.Add(id)) throw new Exception($"Object {id} in two zones.");
        }
        foreach (var st in s.Stack)
        {
            // Spells live on the stack (400.7: hand -> stack new identity).
            // Triggered/activated abilities are stack items whose source is a permanent
            // that stays on the battlefield (or may have left independently per 603).
            if (st.Kind == StackItemKind.Spell)
            {
                if (!s.Objects.TryGetValue(st.SourceObjectId, out var o)) throw new Exception($"Stack #{st.StackId} missing source {st.SourceObjectId}.");
                if (o.Zone != Zone.Stack) throw new Exception($"Stack source {st.SourceObjectId} zone {o.Zone}.");
            }
            else
            {
                if (s.Objects.TryGetValue(st.SourceObjectId, out var o))
                {
                    if (o.Zone != Zone.Battlefield && o.Zone != Zone.Graveyard && o.Zone != Zone.Exile && o.Zone != Zone.Command && o.Zone != Zone.Stack)
                        throw new Exception($"Stack #{st.StackId} ability source {st.SourceObjectId} has unexpected zone {o.Zone}.");
                }
                // Missing source allowed: source may have changed zones / left (603 independence).
            }
        }
        if (s.Players.Length < 2 || s.Players.Length > 6) throw new Exception("Player count out of range.");
        // ---- Phase 2 invariants: watermarks, queue/delayed liveness, combat refs ----
        foreach (var id in s.Objects.Keys)
            if (id >= s.NextObjectId) throw new Exception($"Object id {id} >= watermark {s.NextObjectId}.");
        foreach (var st in s.Stack)
            if (st.StackId >= s.NextStackId) throw new Exception($"Stack id {st.StackId} >= watermark {s.NextStackId}.");
        foreach (var t in s.QueuedTriggers)
        {
            if (t.TriggerId >= s.NextTriggerId) throw new Exception($"Queued trigger {t.TriggerId} >= watermark {s.NextTriggerId}.");
            if (!s.Players[t.Controller].IsAlive) throw new Exception($"Queued trigger {t.TriggerId} for dead player {t.Controller}.");
            if (!LogHasSeq(eng.Log, t.TriggeringEventSeq))
                throw new Exception($"Queued trigger {t.TriggerId} cites missing event {t.TriggeringEventSeq}.");
        }
        foreach (var d in s.DelayedTriggers)
        {
            if (d.TriggerId >= s.NextTriggerId) throw new Exception($"Delayed trigger {d.TriggerId} >= watermark.");
            if (!s.Players[d.Controller].IsAlive) throw new Exception($"Delayed trigger {d.TriggerId} for dead player.");
            if (d.YourStep || d.StepOf != null ? d.FireTurnNumber <= s.TurnNumber && s.ActivePlayer == (d.StepOf ?? d.Controller) && s.Step > d.FireStep : d.FireTurnNumber < s.TurnNumber) throw new Exception($"Delayed trigger {d.TriggerId} missed turn {d.FireTurnNumber} (now {s.TurnNumber}).");
        }
        foreach (var p in s.PlayPermissions ?? ImmutableList<PlayPermission>.Empty) // D99
        {
            if (!s.Players[p.Player].IsAlive) throw new Exception($"Play permission for {p.ObjectId}: player {p.Player} left.");
            if (!s.Objects.TryGetValue(p.ObjectId, out var po) || po.Zone != (p.FromGraveyard ? Zone.Graveyard : Zone.Exile)) throw new Exception($"Play permission for {p.ObjectId}, which is no longer there (400.7).");
        }
        if (s.Combat != null)
        {
            if (!TurnStructure.IsCombatStep(s.Step)) throw new Exception($"Combat state outside combat steps ({s.Step}).");
            foreach (var a in s.Combat.Attackers)
            {
                if (!s.Objects.ContainsKey(a.AttackerId) && !s.Combat.RemovedFromCombat.Contains(a.AttackerId) && !a.RemovedFromCombat)
                    throw new Exception($"Attacker {a.AttackerId} vanished without a removal mark.");
            }
            foreach (var b in s.Combat.Blockers)
            {
                if (!s.Objects.ContainsKey(b.BlockerId) && !s.Combat.RemovedFromCombat.Contains(b.BlockerId))
                    throw new Exception($"Blocker {b.BlockerId} vanished without a removal mark.");
                if (!s.Combat.Attackers.Any(a => a.AttackerId == b.AttackerId))
                    throw new Exception($"Blocker {b.BlockerId} faces unknown attacker {b.AttackerId}.");
            }
            foreach (var o in s.Combat.BlockerOrders)
            {
                if (!s.Combat.Attackers.Any(a => a.AttackerId == o.AttackerId))
                    throw new Exception($"Order for unknown attacker {o.AttackerId}.");
                foreach (var id in o.OrderedBlockerIds)
                    if (!s.Combat.Blockers.Any(b => b.AttackerId == o.AttackerId && b.BlockerId == id))
                        throw new Exception($"Order lists non-blocker {id}.");
            }
        }
        foreach (var l in s.Losers)
            if (s.Players[l].IsAlive) throw new Exception($"Loser {l} is alive.");
        foreach (var p in s.Players)
            if (p.PoisonCounters < 0) throw new Exception("Negative poison.");
        // ---- replacement hook invariants: active entries are a live fold ----
        var seenRepl = new HashSet<int>();
        foreach (var e in s.ReplacementEffects)
        {
            if (!seenRepl.Add(e.Id)) throw new Exception($"Duplicate replacement id {e.Id}.");
            if (e.Id >= s.NextReplacementId) throw new Exception($"Replacement {e.Id} >= watermark {s.NextReplacementId}.");
            if (e.InsteadNode == "preventDamage" && e.PreventAll) // 0.3.31: "all" is never counted (stored amount 0)
            {
                if (e.InsteadAmount != 0 || e.ShieldRemaining != 0) throw new Exception($"Replacement {e.Id} prevent-all carries an amount.");
            }
            else if (e.InsteadNode == "preventDamage")
            {
                if (e.ShieldRemaining <= 0) throw new Exception($"Replacement {e.Id} exhausted shield still active.");
                if (e.ShieldRemaining > e.InsteadAmount) throw new Exception($"Replacement {e.Id} shield above installed amount.");
                if (e.ControllerIndex < 0 && e.ShieldRemaining != e.InsteadAmount && ReplacementEngine.TestPreventAblation == ReplacementEngine.PreventAblation.None)
                    throw new Exception($"Replacement {e.Id} (a permanent's prevention) was counted down (615.10).");
            }
            if (e.InsteadDoubles && (e.InsteadNode != "gainLife" || e.InsteadAmount != 0 || e.ReplacesEvent != "lifeGain"))
                throw new Exception($"Replacement {e.Id} doubling outside lifeGain-replaces gainLife/amount-zero.");
            if (e.InsteadNode == "createToken")
            {
                if (e.InsteadAmount < 1) throw new Exception($"Replacement {e.Id} createToken needs a positive token count.");
                if (e.InsteadTokenId == null) throw new Exception($"Replacement {e.Id} createToken cites no token definition.");
                if (e.ReplacesEvent != "draw" && e.ReplacesEvent != "damage")
                    throw new Exception($"Replacement {e.Id} createToken outside draw/damage.");
                if (!eng.Cards.TryGet(e.InsteadTokenId, out var tok) || tok == null || !tok.IsCreature)
                    throw new Exception($"Replacement {e.Id} createToken cites unknown/non-creature token {e.InsteadTokenId}.");
            }
            else if (e.InsteadTokenId != null)
                throw new Exception($"Replacement {e.Id} non-token edge cites a token definition.");
            if ((e.InsteadNode == "draw" || e.InsteadNode == "gainLife") && e.ReplacesEvent == "damage" && e.InsteadDoubles)
                throw new Exception($"Replacement {e.Id} cross-kind damage edge carries mode=double.");
            if (e.InsteadNode == "draw" && e.ReplacesEvent != "draw" && e.ReplacesEvent != "damage")
                throw new Exception($"Replacement {e.Id} draw edge outside draw/damage.");
            if (e.InsteadNode == "gainLife" && e.ReplacesEvent != "lifeGain" && e.ReplacesEvent != "damage")
                throw new Exception($"Replacement {e.Id} gainLife edge outside lifeGain/damage.");
            if (e.DamageScope != "all" && e.DamageScope != "combat")
                throw new Exception($"Replacement {e.Id} damageScope '{e.DamageScope}' outside all/combat.");
            if (e.DamageScope == "combat" && e.ReplacesEvent != "damage")
                throw new Exception($"Replacement {e.Id} combat scope outside damage.");
            if (e.ControllerIndex >= 0)
            {
                // Spell-anchored (0.2.12): controller-anchored, no battlefield
                // source required (the granting spell resolved and left, or
                // ceased entirely for copies). The source def must be a spell.
                // 0.3.42 (Opal-Eye): or an activated ability that creates a resolution entry (615.7 shield, 609.7a redirect).
                if (!eng.Cards.TryGet(e.SourceDefId, out var sdef) || sdef == null
                    || !(sdef.IsSpell || (sdef.Activated ?? new List<ActivatedDef>()).Any(a => a.Effects.Any(x => x.Effect is CardEffect.PreventDamageShield or CardEffect.RedirectNextDamage))))
                    throw new Exception($"Replacement {e.Id} explicit controller cites non-spell source {e.SourceDefId}.");
                if (e.RedirectTo is int rt && (e.SourceObjectFilter == null || e.InsteadNode != "redirectDamage"))
                    throw new Exception($"Replacement {e.Id} redirect without a chosen source.");
                continue;
            }
            // 614 analog of 611.2a: entries retire when their source leaves,
            // so every active entry's source is on the battlefield. D1 Part C (INT-3): except a 704.3 batch member that already
            // left while its batch is paused; its retirement is logged at the batch end.
            if (eng.SbaBatchDeparted.Contains(e.SourceObjectId)) continue;
            if (!s.Objects.TryGetValue(e.SourceObjectId, out var rsrc))
                throw new Exception($"Replacement {e.Id} source {e.SourceObjectId} missing.");
            if (rsrc.Zone != Zone.Battlefield)
                throw new Exception($"Replacement {e.Id} source not on battlefield (should have retired).");
        }
        // ---- copy hook invariants: active entries are a live fold ----
        var seenCopy = new HashSet<int>();
        foreach (var e in s.CopyEffects)
        {
            if (!seenCopy.Add(e.Id)) throw new Exception($"Duplicate copy id {e.Id}.");
            if (e.Id >= s.NextCopyId) throw new Exception($"Copy {e.Id} >= watermark {s.NextCopyId}.");
            if (eng.SbaBatchDeparted.Contains(e.ObjectId)) continue; // D1 Part C: retired at its batch end
            if (!s.Objects.TryGetValue(e.ObjectId, out var cobj))
                throw new Exception($"Copy {e.Id} object {e.ObjectId} missing.");
            if (cobj.Zone != Zone.Battlefield)
                throw new Exception($"Copy {e.Id} object not on the battlefield (should have retired).");
            if (!eng.Cards.TryGet(e.CopiedDefId, out var cdef) || cdef == null)
                throw new Exception($"Copy {e.Id} cites unknown definition {e.CopiedDefId}.");
        }
        // Log/Seq lockstep: every commit path (Append and AppendReplaced
        // alike) logs in ascending Seq order, so readers may reconstruct with
        // TakeWhile(e => e.Seq <= n). A path that reserves a Seq and logs
        // later-numbered facts before the event itself breaks StateAt
        // silently (TakeWhile stops early and drops the main event).
        for (int i = 1; i < eng.Log.Count; i++)
            if (eng.Log[i].Seq <= eng.Log[i - 1].Seq)
                throw new Exception($"Log order violation at index {i}: Seq {eng.Log[i].Seq} after {eng.Log[i - 1].Seq}.");
        // 616.1 staging sanity: a ReplacementOrderRequest pending holds staged
        // inputs only (matching request/player/candidates, all live); no other
        // pending (or none) holds no staging.
        var rorPending = eng.Pending as ReplacementOrderRequest;
        var czPending = eng.Pending as CommanderZoneChoiceRequest is { Rule: "903.9b" } czq ? czq : null; // CZ part B: the pass stopped to ask
        var ecPending = eng.Pending as EntryChoiceRequest; // 0.3.38 (D71): an entry choice pauses the same pass, with its inputs staged
        bool isReplPending = rorPending != null || czPending != null || ecPending != null;
        var staged = eng.StagedReplacement;
        if (isReplPending != (staged != null))
            throw new Exception("Staging/pending mismatch: ReplacementOrderRequest (or 903.9b answer, or entry choice) pending without (or without) staged inputs.");
        if (isReplPending && staged != null)
        {
            if (eng.Pending!.RequestId != staged.Value.RequestId) throw new Exception("Staged request id mismatch.");
            if (rorPending != null)
            {
                if (rorPending.PlayerIndex != staged.Value.PlayerIndex) throw new Exception("Staged player mismatch.");
                if (!rorPending.CandidateReplacementIds.SequenceEqual(staged.Value.CandidateIds))
                    throw new Exception("Staged candidates mismatch.");
                if (staged.Value.CandidateIds.Length < 2) throw new Exception("Staging requires >= 2 candidates.");
            }
            if (staged.Value.CandidateIds.Distinct().Count() != staged.Value.CandidateIds.Length)
                throw new Exception("Staged candidates contain duplicates.");
            foreach (var id in staged.Value.CandidateIds)
            {
                // C1: a negative id is the moving object's synthesised self entry (never stored): it must decode to one live
                // object, the same for every self entry in the request.
                if (ReplacementEngine.DecodeSelfEntryId(id) is { } se)
                {
                    if (!s.Objects.ContainsKey(se.OldObjectId)) throw new Exception($"Staged self entry {id} names missing object {se.OldObjectId}.");
                    if (staged.Value.CandidateIds.Select(ReplacementEngine.DecodeSelfEntryId).Where(x => x != null).Select(x => x!.Value.OldObjectId).Distinct().Count() != 1)
                        throw new Exception("Staged self entries name more than one moving object.");
                    continue;
                }
                if (!s.ReplacementEffects.Any(e => e.Id == id))
                    throw new Exception($"Staged candidate {id} is not an active replacement.");
            }
        }
        // 0.3.1 activation staging sanity: an Ability* request pending <=> an activation's choices are staged (same source, ability,
        // player); a staged ActivationRemainder pays for an item that is on the stack.
        var actReq = eng.Pending switch
        {
            AbilityTargetsRequest a when a.TriggerId == null => (a.SourceObjectId, a.AbilityIndex, a.PlayerIndex),
            ChooseModesRequest a when a.SpellObjectId == null => (a.SourceObjectId, a.AbilityIndex, a.PlayerIndex), // D95
            ChooseXRequest { SourceStackId: null } a when a.SpellObjectId == null => (a.SourceObjectId, a.AbilityIndex, a.PlayerIndex), // D96
            AlternativeCostRequest a when a.SpellObjectId == null => (a.SourceObjectId, a.AbilityIndex, a.PlayerIndex), // E9a
            AbilityCostChoiceRequest a when a.SpellObjectId == null => (a.SourceObjectId, a.AbilityIndex, a.PlayerIndex), // 0.3.48: a spell's cost choice is cast staging
            AbilityManaPaymentRequest { SourceStackId: null } a => (a.SourceObjectId, a.AbilityIndex, a.PlayerIndex), // E8b: a payment during resolution is an effect's choice
            ManaSourcesRequest { SourceObjectId: int mso, AbilityIndex: int mai } a => (mso, mai, a.PlayerIndex), // 0.3.34 (601.2g)
            _ => ((int, int, int)?)null,
        };
        // 0.3.29: an OptionalEffectRequest <=> its answer is staged, for a stack item that is still there (or an ability mid-list).
        // A payment question (Cost set: ward, 118.12a) is an effect's choice, staged for the player who may pay.
        var oeReq = eng.Pending is OptionalEffectRequest { Cost: null } oq ? (oq.SourceStackId, oq.EffectIndex, oq.PlayerIndex) : ((int, int, int)?)null;
        if (oeReq != eng.StagedOptional)
            throw new Exception($"Staging/pending mismatch: optional effect request {oeReq} vs staged {eng.StagedOptional}.");
        if (oeReq is { } oqv && oqv.Item1 >= 0 && !s.Stack.Any(st => st.StackId == oqv.Item1))
            throw new Exception($"Staged optional effect for stack #{oqv.Item1}, which is not on the stack.");
        // 0.3.28: a trigger's target request (603.3d) <=> that trigger's placement is staged.
        int? ttReq = eng.Pending is AbilityTargetsRequest { TriggerId: int tid } ? tid : null;
        if (ttReq != eng.StagedTriggerTarget)
            throw new Exception($"Staging/pending mismatch: trigger target request {ttReq} vs staged {eng.StagedTriggerTarget}.");
        if (ttReq != null && !s.QueuedTriggers.Any(q => q.TriggerId == ttReq))
            throw new Exception($"Staged trigger target {ttReq} is not a pending trigger.");
        // 0.3.48 (D83): an effect's discard or choose-objects request is pending iff its choice is staged, for the same player.
        int? ecReq = eng.Pending switch { OptionalEffectRequest { Cost: not null } pay => pay.PlayerIndex, ChooseXRequest { SourceStackId: not null } px => px.PlayerIndex, DiscardRequest { Reason: not null } d => d.PlayerIndex, ChooseObjectsRequest c => c.PlayerIndex, ScryRequest sc => sc.PlayerIndex, FreeCastRequest fr => fr.PlayerIndex, ChooseWordRequest cw => cw.PlayerIndex, LibraryLookRequest ll => ll.PlayerIndex, ProliferateRequest pl => pl.PlayerIndex, ManaSourcesRequest { SourceStackId: not null } or AbilityManaPaymentRequest { SourceStackId: not null } => eng.Pending.PlayerIndex, _ => null }; // 0.3.50: scry
        if (ecReq != eng.StagedEffectChoicePlayer)
            throw new Exception($"Staging/pending mismatch: effect choice request {ecReq} vs staged {eng.StagedEffectChoicePlayer}.");
        if (actReq != eng.StagedActivation)
            throw new Exception($"Staging/pending mismatch: activation request {actReq} vs staged {eng.StagedActivation}.");
        if (eng.StagedActivationRemainderStackId is int ars && ars >= 0 && !s.Stack.Any(st => st.StackId == ars && st.Kind == StackItemKind.ActivatedAbility))
            throw new Exception($"Staged ActivationRemainder pays for stack #{ars}, which is not an activated ability on the stack.");
        // 0.3.2: a mana-color choice (mana ability or ability resolution) is pending iff its staging is held, for the same source/ability/player.
        // I: a search decision is pending iff its staging is held, for the same request and searcher (stage named).
        var srReq = eng.Pending switch
        {
            SearchLibraryRequest q => (q.RequestId, q.PlayerIndex, "search"),
            ArrangeLibraryTopRequest q => (q.RequestId, q.PlayerIndex, "arrange"),
            AssignFoundCardsRequest q => (q.RequestId, q.PlayerIndex, "assign"),
            _ => ((int, int, string)?)null,
        };
        if (srReq != eng.StagedSearch) throw new Exception($"Staging/pending mismatch: search request {srReq} vs staged {eng.StagedSearch}.");
        var mcReq = eng.Pending is ManaChoiceRequest mcr ? (mcr.SourceObjectId, mcr.AbilityIndex, mcr.PlayerIndex) : eng.Pending is ChooseManaMixRequest mxr ? (mxr.SourceObjectId, mxr.AbilityIndex, mxr.PlayerIndex) : ((int, int, int)?)null;
        if (mcReq != eng.StagedManaChoice)
            throw new Exception($"Staging/pending mismatch: mana choice request {mcReq} vs staged {eng.StagedManaChoice}.");
        var scReq = eng.Pending is ChooseSourceRequest csr ? (csr.SourceObjectId, csr.AbilityIndex, csr.PlayerIndex) : ((int, int, int)?)null; // 0.3.42
        if (scReq != eng.StagedSourceChoice)
            throw new Exception($"Staging/pending mismatch: source choice request {scReq} vs staged {eng.StagedSourceChoice}.");
        // choose-target staging sanity: a ChooseCopyTargetsRequest pending holds
        // staged inputs only (matching request/player/stack ids, copied spell
        // still on the stack, non-empty options, target count consistent);
        // no other pending (or none) holds choose staging.
        var ccrPending = eng.Pending as ChooseCopyTargetsRequest;
        bool isChoosePending = ccrPending != null;
        var stagedChoose = eng.StagedCopyChoice;
        if (isChoosePending != (stagedChoose != null))
            throw new Exception("Staging/pending mismatch: ChooseCopyTargetsRequest pending without (or without) staged inputs.");
        if (isChoosePending && stagedChoose != null)
        {
            if (ccrPending!.RequestId != stagedChoose.Value.RequestId) throw new Exception("Staged choose request id mismatch.");
            if (ccrPending.PlayerIndex != stagedChoose.Value.PlayerIndex) throw new Exception("Staged choose player mismatch.");
            if (ccrPending.SourceStackId != stagedChoose.Value.CopiedStackId) throw new Exception("Staged choose stack id mismatch.");
            bool anyKind = ccrPending.Current != null; // D116: a triggered or activated ability too; "Twincast" copies a spell only
            if (!s.Stack.Any(st => st.StackId == stagedChoose.Value.CopiedStackId && (anyKind || st.Kind == StackItemKind.Spell)))
                throw new Exception("Staged choose cites a spell no longer on the stack.");
            if (!s.Stack.Any(st => st.StackId == stagedChoose.Value.TwincastStackId && (anyKind || st.Kind == StackItemKind.Spell)))
                throw new Exception("Staged choose cites a resolving spell no longer on the stack.");
            if (ccrPending.Options.IsEmpty) throw new Exception("Staged choose carries no options.");
            if (ccrPending.Current is { } present && (present.IsEmpty || present.Length != ccrPending.Count)) throw new Exception("Staged choose: the targets that may stay aren't the ones it counts (115.7d).");
        }
    }

    /// <summary>Menace fix-up for the fuzz blocker: add one more eligible blocker to a
    /// singly-blocked menace attacker. Returns false when nothing can fix it.</summary>
    public static bool TryFixMenace(GameEngine eng, DeclareBlockersRequest dbr, List<BlockAssignment> asg)
    {
        var counts = new Dictionary<int, int>();
        foreach (var b in asg) { counts.TryGetValue(b.AttackerId, out int n); counts[b.AttackerId] = n + 1; }
        var assigned = asg.Select(b => b.BlockerId).ToHashSet();
        var cards = TestHelpers.Cards();
        foreach (var kv in counts)
        {
            if (kv.Value != 1) continue;
            if (!eng.State.Objects.TryGetValue(kv.Key, out var ao)) continue;
            if (!cards.TryGet(ao.DefinitionId, out var adef) || adef?.Keywords == null) continue;
            if (!adef.Keywords.Contains("menace", StringComparer.OrdinalIgnoreCase)) continue;
            foreach (var o in dbr.LegalBlockers)
            {
                if (assigned.Contains(o.CreatureId)) continue;
                if (!o.CanBlockAttackerIds.Contains(kv.Key)) continue;
                asg.Add(new BlockAssignment(o.CreatureId, kv.Key));
                return true;
            }
        }
        return false;
    }

    public static void RunRandomGame(ulong seed, int maxTurns = 60, int maxSteps = 4000)
    {
        var rng = new Random((int)(seed & 0x7FFFFFFF) + 7919);
        int nPlayers = 2 + (rng.Next() % 2 == 0 ? 0 : rng.Next(1, 3)); // 2-4 mostly, sometimes up to 4
        if (seed % 10 == 0) nPlayers = 2 + (int)(seed % 5); // cover 2-6 across seeds
        nPlayers = Math.Clamp(nPlayers, 2, 6);
        var lands = new[] { "forest", "island", "swamp", "mountain", "plains" };
        var spells = new[] { "grizzly", "rune_mare", "sage_owl", "divination", "murder", "cancel", "twin_seer" };
        var decks = new List<List<string>>();
        for (int p = 0; p < nPlayers; p++)
        {
            var d = new List<string>();
            string land = lands[rng.Next(lands.Length)];
            for (int i = 0; i < 24; i++) d.Add(rng.NextDouble() < 0.8 ? land : lands[rng.Next(lands.Length)]);
            for (int i = 0; i < 16; i++) d.Add(spells[rng.Next(spells.Length)]);
            decks.Add(d);
        }
        var eng = TestHelpers.NewGame(decks, seed);
        int steps = 0;
        int fails = 0;
        while (!eng.State.IsGameOver && eng.State.TurnNumber <= maxTurns && steps++ < maxSteps)
        {
            var pend = eng.Pending;
            if (pend == null)
            {
                // AutoAdvanced to game over or stuck; break.
                break;
            }
            switch (pend)
            {
                case MulliganRequest mr:
                    {
                        // Keep 70%, mulligan max twice (London converges).
                        bool keep = rng.NextDouble() < 0.7 || eng.State.Players[mr.PlayerIndex].MulligansTaken >= 2;
                        var r = eng.SubmitDecision(new MulliganResponse(mr.RequestId, mr.PlayerIndex, keep));
                        if (!r.Ok) throw new Exception($"seed {seed}: mulligan rejected: {r.Rejection}");
                        break;
                    }
                case BottomCardsRequest br:
                    {
                        var shuffled = br.HandCardIds.OrderBy(_ => rng.Next()).Take(br.CountToBottom).ToImmutableArray();
                        var r = eng.SubmitDecision(new BottomCardsResponse(br.RequestId, br.PlayerIndex, shuffled));
                        if (!r.Ok) throw new Exception($"seed {seed}: bottom rejected: {r.Rejection}");
                        break;
                    }
                case PriorityActionRequest pr:
                    {
                        var opts = pr.Available;
                        // Weighted: pass 35%, else random action.
                        PriorityActionResponse resp;
                        if (rng.NextDouble() < 0.35 || opts.Length <= 1)
                            resp = new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass);
                        else
                        {
                            var pick = opts[1 + rng.Next(opts.Length - 1)];
                            resp = new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, pick.Type, pick.CardObjectId);
                        }
                        var r = eng.SubmitDecision(resp);
                        if (!r.Ok)
                        {
                            // Legal rejections (e.g. short mana) are fine; force pass after 3 fails.
                            if (++fails > 3)
                            {
                                var rp = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                                if (!rp.Ok) throw new Exception($"seed {seed}: even pass rejected: {rp.Rejection}");
                                fails = 0;
                            }
                        }
                        else fails = 0;
                        break;
                    }
                case TargetSelectionRequest tr:
                    {
                        if (tr.Options.IsEmpty && tr.Min is not 0) throw new Exception($"seed {seed}: no target options but request emitted.");
                        var r = AnswerCastTargets(eng, tr, rng);
                        if (!r.Ok) throw new Exception($"seed {seed}: target rejected: {r.Rejection}");
                        break;
                    }
                case ManaPaymentRequest mr2:
                    {
                        var r = eng.SubmitDecision(new ManaPaymentResponse(mr2.RequestId, mr2.PlayerIndex, null));
                        if (!r.Ok)
                        {
                            // Insufficient mana: will be retried as pass by priority loop (pending reverts? No:
                            // our engine keeps ManaPayment pending after rejection. Force-cancel by passing?
                            // Simplest: leave pending; next loop picks... but pending is still mana, not priority.
                            // To escape, we must pass priority — but we can't from mana state. Instead treat as
                            // expected rejection and back out: the engine has no cancel, so count it and
                            // continue passing? Actually rejection leaves ManaPayment pending; random agent would
                            // retry forever. Break out by tapping lands? Can't (not priority). This is a design
                            // trap: agent attempted an unpayable cast. In real play the player wouldn't announce it.
                            // Our Available includes unpayable casts, so agent can get stuck. Workaround: the test
                            // harness cannot cancel; so we fail the game as "agent error", not engine error —
                            // but to keep fuzz moving, restart loop by forcing a pass via reflection? No.
                            // Instead: this state is agent-induced deadlock; throw a special exception and let
                            // RunRandomGame catch it as an agent mistake (not counted as engine bug) by
                            // rebuilding? Simpler: since Engine has no cancel-cast, avoid announcing unpayable
                            // casts in the first place: check CanPay before picking CastSpell.
                            throw new Exception($"seed {seed}: agent chose unpayable cast (harness flaw): {r.Rejection}");
                        }
                        break;
                    }
                case TriggerOrderRequest tor:
                    {
                        var order = tor.TriggerIds.OrderBy(_ => rng.Next()).ToImmutableArray();
                        var r = eng.SubmitDecision(new TriggerOrderResponse(tor.RequestId, tor.PlayerIndex, order));
                        if (!r.Ok) throw new Exception($"seed {seed}: order rejected: {r.Rejection}");
                        break;
                    }
                case EntryChoiceRequest ecr:
                    {
                        var r = eng.SubmitDecision(new EntryChoiceResponse(ecr.RequestId, ecr.PlayerIndex, ecr.EntryKind == "creatureType" ? SeededWord(eng, ecr.PlayerIndex, ecr.Options, rng) : TestHelpers.EntryPick(ecr, rng)));
                        if (!r.Ok) throw new Exception($"seed {seed}: entry choice rejected: {r.Rejection}");
                        break;
                    }
                case ReplacementOrderRequest ror:
                    {
                        var order = ror.CandidateReplacementIds.OrderBy(_ => rng.Next()).ToImmutableArray();
                        var r = eng.SubmitDecision(new ReplacementOrderResponse(ror.RequestId, ror.PlayerIndex, order));
                        if (!r.Ok) throw new Exception($"seed {seed}: replacement order rejected: {r.Rejection}");
                        break;
                    }
                case ChooseCopyTargetsRequest ccr:
                    {
                        // Unreachable with the fixed fuzz decks (no copy cards),
                        // but answered randomly like every other choice so the
                        // driver stays total if that ever changes.
                        var picks = LeaveTests.CopyPicks(eng, ccr, rng); // empty = keep the old targets (ruling 2d60a72 F4)
                        var r = eng.SubmitDecision(new ChooseCopyTargetsResponse(ccr.RequestId, ccr.PlayerIndex, picks));
                        if (!r.Ok) throw new Exception($"seed {seed}: choose-copy rejected: {r.Rejection}");
                        break;
                    }
                case AbilityTargetsRequest atr:
                    {
                        if (atr.Options.IsEmpty) throw new Exception($"seed {seed}: ability target request with no options.");
                        var r = AnswerAbilityTargets(eng, atr, rng); // 0.3.48 (O-50): a refused (unaffordable) target is retried, as a cast's
                        if (!r.Ok) throw new Exception($"seed {seed}: ability target rejected: {r.Rejection}");
                        break;
                    }
                case ChooseModesRequest or GiftRequest or ChooseXRequest: // D95: any modes that can be chosen; anyone, or nobody; D96: any X up to 8
                    {
                        var r = eng.SubmitDecision(eng.Pending is ChooseModesRequest md ? ModesTests.AnyModes(md, rng) : eng.Pending is ChooseXRequest xq ? XCostTests.AnyX(xq, rng) : ModesTests.AnyGift((GiftRequest)eng.Pending!, rng));
                        if (!r.Ok) throw new Exception($"seed {seed}: modes or gift rejected: {r.Rejection}");
                        break;
                    }
                case AlternativeCostRequest alt: // E9a: any affordable way
                    {
                        var ways = Enumerable.Range(0, alt.Options.Length).Where(i => alt.Options[i].Affordable).ToList();
                        var r = eng.SubmitDecision(new AlternativeCostResponse(alt.RequestId, alt.PlayerIndex, ways[rng.Next(ways.Count)]));
                        if (!r.Ok) throw new Exception($"seed {seed}: alternative cost rejected: {r.Rejection}");
                        break;
                    }
                case AbilityCostChoiceRequest acr:
                    {
                        var r = eng.SubmitDecision(new AbilityCostChoiceResponse(acr.RequestId, acr.PlayerIndex, rng.Next(acr.Options.Length)));
                        if (!r.Ok) throw new Exception($"seed {seed}: ability cost choice rejected: {r.Rejection}");
                        break;
                    }
                case AbilityManaPaymentRequest amr:
                    {
                        var r = eng.SubmitDecision(new AbilityManaPaymentResponse(amr.RequestId, amr.PlayerIndex, rng.Next(amr.Options.Length)));
                        if (!r.Ok) throw new Exception($"seed {seed}: ability mana rejected: {r.Rejection}");
                        break;
                    }
                case ManaSourcesRequest msq: // 0.3.34 (601.2g): a seeded choice of sources
                    {
                        var r = eng.SubmitDecision(ManaSourcesBot.Respond(msq, rng));
                        if (!r.Ok) throw new Exception($"seed {seed}: mana sources rejected: {r.Rejection}");
                        break;
                    }
                case ChooseManaMixRequest mxq: // D102
                    {
                        var r = eng.SubmitDecision(ManaMixTests.AnyMix(mxq, rng));
                        if (!r.Ok) throw new Exception($"seed {seed}: mana mix rejected: {r.Rejection}");
                        break;
                    }
                case ManaChoiceRequest mcq:
                    {
                        var r = eng.SubmitDecision(new ManaChoiceResponse(mcq.RequestId, mcq.PlayerIndex, rng.Next(mcq.Options.Length)));
                        if (!r.Ok) throw new Exception($"seed {seed}: mana choice rejected: {r.Rejection}");
                        break;
                    }
                case ChooseSourceRequest csq:
                    {
                        var r = eng.SubmitDecision(new ChooseSourceResponse(csq.RequestId, csq.PlayerIndex, csq.Options[rng.Next(csq.Options.Length)]));
                        if (!r.Ok) throw new Exception($"seed {seed}: source choice: {r.Rejection}");
                        break;
                    }
                case AttackCostRequest acq: // 0.3.42 (D77): pay with the suggested sources, or take the attack back one time in eight
                    {
                        var r = eng.SubmitDecision(AttackCostBot.Respond(acq, rng));
                        if (!r.Ok) throw new Exception($"seed {seed}: attack cost: {r.Rejection}");
                        break;
                    }
                case OptionalEffectRequest oeq: // 0.3.29: "you may", yes three times in four
                    {
                        var r = eng.SubmitDecision(new OptionalEffectResponse(oeq.RequestId, oeq.PlayerIndex, rng.NextDouble() < 0.75));
                        if (!r.Ok) throw new Exception($"seed {seed}: optional effect rejected: {r.Rejection}");
                        break;
                    }
                case SearchLibraryRequest or ArrangeLibraryTopRequest or AssignFoundCardsRequest: // I: a seeded search answer
                    {
                        var r = eng.SubmitDecision(SearchBot.Respond(eng.Pending, rng)!);
                        if (!r.Ok) throw new Exception($"seed {seed}: search answer rejected: {r.Rejection}");
                        break;
                    }
                case DiscardRequest dr:
                    {
                        var disc = dr.HandCardIds.OrderBy(_ => rng.Next()).Take(dr.CountToDiscard).ToImmutableArray();
                        var r = eng.SubmitDecision(new DiscardResponse(dr.RequestId, dr.PlayerIndex, disc));
                        if (!r.Ok) throw new Exception($"seed {seed}: discard rejected: {r.Rejection}");
                        break;
                    }
                case FreeCastRequest fcq: // D100
                    {
                        var r = eng.SubmitDecision(CastFreeTests.AnyFree(fcq, rng));
                        if (!r.Ok) throw new Exception($"seed {seed}: free cast rejected: {r.Rejection}");
                        break;
                    }
                case ScryRequest scq: // 0.3.50 (701.22a): a seeded split of the cards between top and bottom, each part in a seeded order
                    {
                        var mix = scq.Cards.OrderBy(_ => rng.Next()).ToImmutableArray();
                        int k = rng.Next(mix.Length + 1);
                        var r = eng.SubmitDecision(new ScryResponse(scq.RequestId, scq.PlayerIndex, mix.Take(k).ToImmutableArray(), mix.Skip(k).ToImmutableArray()));
                        if (!r.Ok) throw new Exception($"seed {seed}: scry rejected: {r.Rejection}");
                        break;
                    }
                case ProliferateRequest plr: // E9b: a seeded subset
                    {
                        var pr1 = eng.SubmitDecision(new ProliferateResponse(plr.RequestId, plr.PlayerIndex, plr.Permanents.Where(_ => rng.Next(2) == 0).ToImmutableArray(), plr.Players.Where(_ => rng.Next(2) == 0).ToImmutableArray()));
                        if (!pr1.Ok) throw new Exception("Proliferate: " + pr1.Rejection?.Reason); break;
                    }
                case LibraryLookRequest { Groups: not null } rlr: // D96: a seeded legal choice
                    { var rl = eng.SubmitDecision(XCostTests.AnyTake(rlr, rng)); if (!rl.Ok) throw new Exception("reveal and choose: " + rl.Rejection?.Reason); break; }
                case LibraryLookRequest llr: // E8b: a seeded take, else a seeded graveyard
                    {
                        var tk = llr.Least == 1 ? ImmutableArray.Create(llr.Eligible[rng.Next(llr.Eligible.Length)]) : rng.Next(2) == 0 ? llr.Eligible.Take(1).ToImmutableArray() : ImmutableArray<int>.Empty; // D110: hideaway takes one
                        var lr = eng.SubmitDecision(new LibraryLookResponse(llr.RequestId, llr.PlayerIndex, tk, llr.MayGraveyard && tk.IsEmpty && rng.Next(2) == 0 ? llr.Cards : ImmutableArray<int>.Empty));
                        if (!lr.Ok) throw new Exception("LibraryLook: " + lr.Rejection?.Reason); break;
                    }
                case ChooseWordRequest cwr: // E8b: a seeded word
                    { var wr = eng.SubmitDecision(new ChooseWordResponse(cwr.RequestId, cwr.PlayerIndex, SeededWord(eng, cwr.PlayerIndex, cwr.Options, rng))); if (!wr.Ok) throw new Exception("ChooseWord: " + wr.Rejection?.Reason); break; }
                case ChooseObjectsRequest cor: // 0.3.48: a seeded choice of Count objects
                    {
                        var r = eng.SubmitDecision(new ChooseObjectsResponse(cor.RequestId, cor.PlayerIndex, AnyObjects(cor, rng)));
                        if (!r.Ok) throw new Exception($"seed {seed}: choose objects rejected: {r.Rejection}");
                        break;
                    }
                default:
                    throw new Exception($"seed {seed}: unknown request {pend.GetType().Name}");
            }
            if (steps % 50 == 0) ValidateState(eng);
        }
        ValidateState(eng);
        // Replay check on a sample of games (every 100th) to keep fuzz fast.
        if (seed % 100 == 0)
        {
            var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
            if (!GameSerialization.StatesEqual(eng.State, rebuilt))
                throw new Exception($"seed {seed}: replay mismatch");
        }
    }

    /// <summary>0.3.38 regression (builder's own bug, found by the batch 3 fuzz arm): seed 51 offered an activation whose mana plan
    /// needed tagged (rider) mana already in the pool. PlanFor's whole-set check counted it, its step check did not, and no variant
    /// was left to pick ("Sequence contains no elements"). PlanFor now flattens the pool once, as Feasible does. The game runs to
    /// its end through ValidateState, and its log replays to the same state.</summary>
    [MtgTest]
    public static void Test_Fuzz_B3_Seed51_TaggedManaPlan()
    {
        GameEngine? last = null;
        OnGameEnd = (_, e) => last = e;
        try { RunOneManaAwareSeed(51); }
        finally { OnGameEnd = null; }
        Assert.True(last != null, "seed 51 played to its end");
        Assert.True(GameSerialization.StatesEqual(last!.State, GameEngine.RebuildFromLog(last.Log.ToList())), "seed 51 replays from its log");
    }

    public static string RunSeedRangeJson(int start, int count)
    {
        for (ulong seed = (ulong)start; seed < (ulong)(start + count); seed++)
            RunOneManaAwareSeed(seed);
        return $"ok {start}-{start + count - 1}";
    }

    /// <summary>CZ (0.3.23) reach for the command-zone arm (ruling 4a1c595 part A item 3).</summary>
    public sealed class CzReach
    {
        public int Games, Cast, Tax, Ret704_6d, Ret903_9b, Declined, Damage21;
        public override string ToString() => $"CZ-REACH games={Games} cmdCast={Cast} cmdTax={Tax} ret704_6d={Ret704_6d} ret903_9b={Ret903_9b} cmdDeclined={Declined} cmdDamage21={Damage21}";
    }

    /// <summary>D122: in each random game one player gets this many copies of one token early (0: none, as in the suite's games).</summary>
    internal static int TestTokens;
    /// <summary>At the first empty stack of turn 3 or later: tokens that a card of the pool makes in the even games, copies of a creature of the pool, whatever it does, in
    /// the others (a fifth as many: they answer each other).</summary>
    private static bool MakeCrowd(GameEngine eng, ulong seed, int count)
    {
        if (eng.State.TurnNumber < 3 || !eng.State.Stack.IsEmpty || eng.Pending is not PriorityActionRequest q) return false;
        var made = eng.Cards.All.Select(d => d.TokenId).Where(t => t != null).Distinct().OrderBy(t => t, StringComparer.Ordinal).ToList();
        var creatures = eng.Cards.All.Where(d => d.Supported && d.Types?.Contains("Creature") == true && !d.IsLegendary).Select(d => d.Id).OrderBy(t => t, StringComparer.Ordinal).ToList();
        string tok = seed % 2 == 0 && made.Count > 0 ? made[(int)(seed / 2 % (ulong)made.Count)]! : creatures[(int)(seed * 7 % (ulong)creatures.Count)];
        typeof(GameEngine).GetMethod("CreateTokens", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(eng, new object?[] { tok, q.PlayerIndex, seed % 2 == 0 ? count : count / 5, null, "a crowd", false });
        eng.TestSetLife(q.PlayerIndex, eng.State.Players[q.PlayerIndex].Life); // the game goes on from here
        return true;
    }

    public static void RunOneManaAwareSeed(ulong seed, Reach? reach = null, CzReach? cz = null, int? players = null)
    {
            var pool = ExamplePool();
            var cardDb = pool?.db ?? TestHelpers.Cards();
            var rng = new Random((int)(seed & 0x7FFFFFFF) + 7919);
            int nPlayers = seed % 10 == 0 ? 2 + (int)(seed % 5) : (rng.NextDouble() < 0.5 ? 2 : 2 + rng.Next(1, 3));
            nPlayers = Math.Clamp(nPlayers, 2, 6);
            if (players is int forced) nPlayers = forced; // 0.3.32: PlayerSurfaceTests' 4-player games (the random streams are unchanged)
            var lands = new[] { "forest", "island", "swamp", "mountain", "plains" };
            var spells = new[] { "grizzly", "rune_mare", "sage_owl", "divination", "murder", "cancel", "twin_seer",
                "sky_drake", "giant_spider", "first_blade", "twin_axe", "venom_snake", "trample_beast",
                "soul_warden", "vigilant_guard", "swift_goblin", "sneak_thief", "pacifist_wall", "adamant_golem",
                "shroud_elf", "ward_mage", "flash_spirit", "mire_imp", "fleeing_scout", "war_herald", "dawn_priest",
                "dusk_rogue", "loyal_squire", "blood_scribe", "anthem_bearer", "omen_heron" };
            if (pool != null) spells = spells.Concat(pool.Value.exampleIds).ToArray();
            spells = spells.Concat(BCards.Ids).ToArray(); // 0.3.1 (slice B1): test-side activated-ability cards (in the pool db)
            spells = spells.Concat(AeEquipmentTests.Ids).ToArray(); // 0.3.5 (slice AE): artifacts and Equipment (in the pool db)
            spells = spells.Concat(PerchanceTriggerTests.FuzzIds).ToArray(); // 0.3.7 (slice E1): watchers, tokens, a destroyAll
            var exampleSet = pool == null ? new HashSet<string>() : pool.Value.exampleIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool sawStolen = false;
            var seen = new LoopSeen(); // 0.3.31 slice 6: the decision switch is shared with the four-deck game (DeckGameTests)
            var decks = new List<List<string>>();
            for (int p = 0; p < nPlayers; p++)
            {
                var d = new List<string>();
                string land = lands[rng.Next(lands.Length)];
                for (int i = 0; i < 24; i++) d.Add(rng.NextDouble() < 0.8 ? land : lands[rng.Next(lands.Length)]);
                for (int i = 0; i < 16; i++) d.Add(spells[rng.Next(spells.Length)]);
                // 0.3.8 (slice E2): two attack/combat-damage watchers per deck from their own stream, so the main draw sequence (and the
                // rare paths it reaches, e.g. activationPaused) is unchanged by the addition.
                var e2rng = new Random(unchecked((int)(seed * 31 + (ulong)p)));
                for (int i = 0; i < 2; i++) d.Add(PerchanceTriggerTests.E2FuzzIds[e2rng.Next(PerchanceTriggerTests.E2FuzzIds.Length)]);
                // 0.3.10 (slice C1): two entry-replacement cards per deck, from their own stream, in half the seeds
                // (seed % 4 in {1, 2}). Adding cards reshuffles a game, and activationPaused is reached by two seeds only
                // (387 and 788 before C1); the other half keeps its pre-C1 games, both of those seeds included.
                if (seed % 4 is 1 or 2)
                {
                    var c1rng = new Random(unchecked((int)(seed * 37 + (ulong)p)));
                    for (int i = 0; i < 2; i++) d.Add(C1Tests.FuzzIds[c1rng.Next(C1Tests.FuzzIds.Length)]);
                }
                // 0.3.15 (slice H1, ruling 2b38e8b): two Plateaus (two intrinsic mana abilities, 305.6) per deck in a quarter of the seeds
                // (seed % 4 == 3, disjoint from C1's), added without drawing from any random stream, so the other seeds keep their games.
                if (seed % 4 == 3) { d.Add(HTests.PlateauId); d.Add(HTests.PlateauId); }
                // 0.3.16 (slice I, ruling 8217061): Cultivate, Rampant Growth, Dwarven Recruiter and two Dwarves in seed % 4 == 0 (the
                // last quarter), added without drawing from any random stream.
                if (seed % 4 == 0) d.AddRange(new[] { "cultivate", "rampant_growth", "dwarven_recruiter", "i_dwarf", "i_dwarf" });
                // 0.3.21 (cost modifiers part 1, ruling d4391ad): two Pearl Medallions, a Defense Grid and a Sphere of Resistance in
                // seed % 8 == 3 (half of the Plateau seeds, so white mana is there), added without drawing from any random stream. The
                // Sphere is there for costIncreased: the bots rarely cast in another player's turn, so the Grid alone is never seen.
                if (seed % 8 == 3) d.AddRange(new[] { "pearl_medallion", "pearl_medallion", "defense_grid", "sphere_of_resistance" });
                // 0.3.22 (cost modifiers part 2, ruling 11dcff7): two Dwarven Maulers, two Equip {1} swords and two {3}{W} spells that
                // cost {1} less per creature you control, in the same seeds as part 1's (seed % 8 == 3: Plateau's red and white mana),
                // added without drawing from any random stream. Not seed % 8 == 7: the one activationPaused game is there (measured:
                // adding them there took activationPaused from 1 to 0).
                if (seed % 8 == 3) d.AddRange(new[] { "dwarven_mauler", "dwarven_mauler", "t_sword", "t_sword", "t_rally", "t_rally" });
                // 0.3.29 ("you may", ruling 55a36c4 slice 4b): two "When this enters, you may draw a card" creatures and two "{T}: You may
                // gain 1 life. If you do, draw a card" artifacts in seed % 8 == 5, added without drawing from any random stream, so the
                // other seeds keep their games. The bots answer yes three times in four: both answers are reached.
                if (seed % 8 == 5) d.AddRange(new[] { "ym_scholar", "ym_scholar", "ym_lamp", "ym_lamp" });
                // 0.3.30 (dice, ruling 348cdd9 slice 5): two "{T}: roll a d20" artifacts, two "when this enters, roll two d6" creatures, two
                // Vrondiss (roll -> may deal 1 to itself -> enrage) and a "whenever a player rolls" watcher in seed % 8 == 6 (disjoint from
                // the "you may" seeds), added without drawing from any random stream, so the other seeds keep their games.
                if (seed % 8 == 6) d.AddRange(new[] { "dx_die", "dx_die", "dx_roller", "dx_roller", "dx_vrondiss", "dx_vrondiss", "dx_watcher" });
                // 0.3.33 (multi-type cards, ruling 5d9d7e3): one of each new combination (Artifact Creature, Enchantment Creature, Artifact
                // Land, Artifact Enchantment, Land Creature, a creature Equipment) in seed % 8 is 1 or 2, added without drawing from any
                // random stream, so the other seeds keep their games. TestExcludeMultiType (fuzz-digest exclude-multitype) leaves them
                // out: the old digest is reproduced (the report's proof).
                if (seed % 8 is 1 or 2 && !TestExcludeMultiType) d.AddRange(MultiTypeTests.FuzzIds);
                // 0.3.36 (card batch 1, ruling 3e2c7b6): a protection-from-black creature, Greaves (haste, shroud), Regalia (ward {2}, can't
                // be blocked), Boots (nonbasic landwalk), Wrench (a granted activated ability) and Mirror Shield (a granted trigger with a
                // partner) in seed % 8 == 4, added without drawing from any random stream, so the other seeds keep their games.
                // TestExcludeBatch1 (fuzz-digest exclude-batch1) leaves them out: the old digest is reproduced (the report's proof).
                if (seed % 8 == 4 && !TestExcludeBatch1) d.AddRange(Batch1FuzzIds);
                // 0.3.37 (card batch 2, ruling 6233943): hone counters (Dwalin), a group counter trigger (Cathars), a cast trigger
                // (Infantry), a tapped trigger with `is` (Skald), a becomesTarget watcher with `by` (Thunderbreak), attacks alone
                // (Exemplar), triggerPlayer (Gimli), eventAmount + damage source + a chosen target of any controller (Wrathful), a dies
                // watcher of artifacts (Soulcleaver), entered untapped (Mine) and a warded chosen target (PumpFoe) in seed % 8 == 0,
                // added without drawing from any random stream. TestExcludeBatch2 (fuzz-digest exclude-batch2) leaves them out.
                if (seed % 8 == 0 && !TestExcludeBatch2) d.AddRange(Batch2FuzzIds);
                // 0.3.38 (card batch 3, ruling 72e517c-batch3, walkthrough §9.2): the batch's cards in seed % 8 == 3 (Plateau's red and
                // white mana: hybrid {R/W}, Fili's and the Orb's spells), with Authority of the Consuls on even seats and two reveal lands
                // on odd ones, so other-scope entries and entry choices meet; added without drawing from any random stream.
                // TestExcludeBatch3 (fuzz-digest exclude-batch3) leaves them out: the old digest is reproduced (the report's proof).
                if (seed % 8 == 3 && !TestExcludeBatch3) { d.AddRange(Batch3FuzzIds); d.AddRange(p % 2 == 0 ? new[] { "b3_authority" } : new[] { "b3_rland", "b3_rland" }); }
                // 0.3.42 (card batch 4, walkthrough §16): the batch's cards in seed % 8 == 5 (beside the "you may" cards), damage, attack
                // tax and cast limits on even seats and combat, equipment and mana on odd ones, so a taxed attack meets Genji's extra
                // combat and Thorin's equip; added without drawing from any random stream. TestExcludeBatch4 (fuzz-digest exclude-batch4,
                // or restore-0.3.41) leaves them out.
                if (seed % 8 == 5 && !TestExcludeBatch4) d.AddRange(p % 2 == 0 ? Batch4EvenIds : Batch4OddIds);
                // 0.3.55 (Sir, 2026-12-23): every shape card since batch 5 in seed % 8 is 4 or 6, one group of them per seat in turn with lands
                // for them; added without drawing from any random stream. TestExcludeShapes (fuzz-digest exclude-shapes) leaves them out.
                if (seed % 8 is 4 or 6 && !TestExcludeShapes) { d.AddRange(ShapeGroup((int)(seed / 8) + (seed % 8 == 6 ? 3 : 0) + p)); foreach (var (l, n) in new[] { ("plateau", 14), ("forest", 4), ("island", 2) }) d.AddRange(Enumerable.Repeat(l, n)); }
                // E10: the later groups in seed % 8 == 1, the same way (not 7: the only paused activation is there).
                if (seed % 8 == 1 && !TestExcludeShapes) { d.AddRange(ShapeGroup((int)(seed / 8) + p, later: true)); d.AddRange(Enumerable.Repeat("plateau", 10)); }
                // Ward (D94): Esper Sentinel, creatures with ward, removal to aim at them and mana to pay with, in seed % 8 == 2, the same way.
                if (seed % 8 == 2 && !TestExcludeShapes) d.AddRange(WardDeck);
                if (seed % 8 == 3 && !TestExcludeShapes) d.AddRange(ModesDeck); // D95
                if (seed % 8 == 0 && !TestExcludeShapes) d.AddRange(XDeck); // D96
                if (cz == null && ConvokeGame(seed, players)) d.AddRange(ConvokeDeck); // D97
                if (AuraGame(seed)) d.AddRange(AuraDeck); // D98
                if (ExileGame(seed)) d.AddRange(ExileDeck); // D99
                if (FreeCastGame(seed)) d.AddRange(FreeCastDeck); // D100
                if (WaysGame(seed)) d.AddRange(WaysDeck); // D101
                if (MixGame(seed)) d.AddRange(MixDeck); // D102
                if (BannerGame(seed)) d.AddRange(BannerDeck); // D103
                if (CopyTokenGame(seed)) d.AddRange(CopyTokenDeck); // D104
                if (CombatGame(seed)) d.AddRange(CombatDeck); // D105
                if (TypesGame(seed)) d.AddRange(TypesDeck); // D106
                if (ClassGame(seed)) d.AddRange(ClassDeck); // D109
                if (HiddenGame(seed)) d.AddRange(HiddenDeck); // D110
                if (MonarchGame(seed)) d.AddRange(MonarchDeck); // D112 to D114
                if (StackCopyGame(seed)) d.AddRange(StackCopyDeck); // D116
                if (AttackDutyGame(seed)) d.AddRange(AttackDutyDeck); // D117
                if (DescribedGame(seed)) d.AddRange(DescribedDeck); // D127
                if (ComposedGame(seed)) d.AddRange(ComposedDeck); // D132
                if (GroupGame(seed)) d.AddRange(GroupDeck); // D133
                if (ChooseGame(seed)) d.AddRange(ChooseDeck); // D134
                if (SagaGame(seed)) d.AddRange(SagaDeck); // D118
                if (PrepareGame(seed)) d.AddRange(PrepareDeck); // D119
                if (WalkerGame(seed)) d.AddRange(seed % 64 == 44 ? WalkerCards : WalkerDeck); // D107, D108
                decks.Add(d);
            }
            GameEngine eng;
            if (cz != null)
            {
                // CZ arm: each player gets one commander (a quarter of seats two), from its own stream, and removal so 704.6d is
                // reached; 40 life (903.7). The 1000 seeded games never come here (cz == null), so their bytes are unchanged.
                var commanders = new List<List<string>>();
                for (int p = 0; p < nPlayers; p++)
                {
                    var crng = new Random(unchecked((int)(seed * 41 + (ulong)p)));
                    var ids = CommandZoneTests.CommanderIds;
                    var mine = new List<string> { ids[crng.Next(ids.Length)] };
                    if (crng.NextDouble() < 0.25) { var second = ids[crng.Next(ids.Length)]; if (second != mine[0]) mine.Add(second); }
                    commanders.Add(mine);
                    decks[p].AddRange(new[] { "cz_slay", "cz_slay", "cz_exile", "cz_exile", "cz_bounce", "cz_bounce", "cz_tuck" }); // 0.3.24: a bounce and a tuck for 903.9b
                }
                eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = nPlayers, Decklists = decks, Seed = seed, Cards = cardDb, CommandZone = commanders, StartingLife = 40 });
            }
            else if ((seed % 8 is 1 or 4 or 6 || ExileGame(seed) || FreeCastGame(seed) || WaysGame(seed) || MixGame(seed) || BannerGame(seed) || CopyTokenGame(seed) || CombatGame(seed) || ClassGame(seed) || HiddenGame(seed) || MonarchGame(seed) || TypesGame(seed) || WalkerGame(seed) || StackCopyGame(seed) || AttackDutyGame(seed) || SagaGame(seed) || PrepareGame(seed) || DescribedGame(seed) || ComposedGame(seed) || GroupGame(seed) || ChooseGame(seed)) && !TestExcludeShapes && players == null) // 0.3.55: Commander's 40 life (903.7), so games last until six-mana shapes are cast
                eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = nPlayers, Decklists = decks, Seed = seed, Cards = cardDb, StartingLife = 40 });
            else if (ConvokeGame(seed, players)) // D97
                eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = nPlayers, Decklists = decks, Seed = seed, Cards = cardDb, StartingLife = 40, CommandZone = decks.Select(_ => new List<string> { ConvokeShapes + "the-wandering-rescuer" }).ToList() });
            else eng = TestHelpers.NewGame(decks, seed, cardDb);
            int steps = 0, played = players != null ? 0 : DescribedGame(seed) ? SetUpDescribed(eng) : ComposedGame(seed) ? SetUpComposed(eng) : GroupGame(seed) ? SetUpGroup(eng) : ChooseGame(seed) ? SetUpChoose(eng) : AuraGame(seed) ? SetUpExiledAura(eng) : ExileGame(seed) ? SetUpExile(eng, seed % 32 == 5) : FreeCastGame(seed) ? SetUpFreeCast(eng) : MixGame(seed) ? SetUpMix(eng) : BannerGame(seed) ? SetUpBanner(eng) : CopyTokenGame(seed) ? SetUpCopyToken(eng) : CombatGame(seed) ? SetUpCombat(eng) : ClassGame(seed) ? SetUpClass(eng) : HiddenGame(seed) ? SetUpHidden(eng) : MonarchGame(seed) ? SetUpMonarch(eng) : TypesGame(seed) ? SetUpTypes(eng) : WalkerGame(seed) ? SetUpWalkers(eng, seed % 64 == 44) : StackCopyGame(seed) ? SetUpStackCopy(eng) : AttackDutyGame(seed) ? SetUpAttackDuty(eng) : SagaGame(seed) ? SetUpSaga(eng) : PrepareGame(seed) ? SetUpPrepare(eng) : 0; // the log index where the random play starts
            bool crowded = false;
            // Log cap: token-snowball games (hoarder_loot: every draw makes a token) reach 100k+ events and
            // minutes of runtime; a deterministic cap keeps the fuzz bounded (the game just ends there).
            while (!eng.State.IsGameOver && eng.State.TurnNumber <= 60 && steps++ < 4000 && eng.Log.Count < LogCap)
            {
                // 0.3.9 (ruling 7a205ad): `stolen` = some permanent's derived (layer-2) controller differs from its stored one.
                // Gated on a live setController entry so the per-step derivation is only paid when control can have moved.
                if (!sawStolen && eng.State.ContinuousEffects.Any(c => c.Node == "setController"))
                    sawStolen = eng.State.Battlefield.Any(id => eng.State.Objects.TryGetValue(id, out var so)
                        && EffectHooks.DerivedController(so, eng.State, eng.Cards) != so.ControllerIndex);
                if (TestTokens > 0 && !crowded) crowded = MakeCrowd(eng, seed, TestTokens);
                var pend = eng.Pending;
                if (pend == null) break;
                OnStep?.Invoke(seed, eng); // 0.3.32: PlayerSurfaceTests' checks, before the decision (null in the suite's fuzz)
                RandomDecision(eng, pend, rng, seed, seen);
                if (steps % 200 == 0) ValidateState(eng);
                PlayerFactsHold(eng);
                if (steps % 10 == 0 && eng.Pending is PriorityActionRequest asked) ManaViewTests.FactsHold(eng, asked); // D124
            }
            ValidateState(eng);
            if (reach != null) foreach (var e in eng.Log) if (e is ObjectMovedZoneEvent { NewObject.Zone: Zone.Battlefield or Zone.Stack } zm && zm.NewObject.DefinitionId.StartsWith(ShapePrefix, StringComparison.Ordinal))
                reach.ShapesPlayed[zm.NewObject.DefinitionId] = reach.ShapesPlayed.GetValueOrDefault(zm.NewObject.DefinitionId) + 1;
            // Earthquake Dragon ({14}{G}, "gy only") is in for its graveyard ability, so activating that is its play.
            if (reach != null) foreach (var e in eng.Log) if (e is AbilityActivatedEvent { Item.DefinitionId: ShapePrefix + "b6a3-quake" } aa)
                reach.ShapesPlayed[aa.Item.DefinitionId] = reach.ShapesPlayed.GetValueOrDefault(aa.Item.DefinitionId) + 1;
            if (reach != null && (seed % 8 is 1 or 2 or 4 or 6 || ConvokeGame(seed, players) || AuraGame(seed) || ExileGame(seed) || FreeCastGame(seed) || WaysGame(seed) || MixGame(seed) || BannerGame(seed) || CopyTokenGame(seed))) CountShapeUse(eng, reach, played);
            OnGameEnd?.Invoke(seed, eng); // 0.3.32: the fuzz-digest command's seam (test-only; null in the suite)
            if (seed % 10 == 0)
            {
                var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
                if (!GameSerialization.StatesEqual(eng.State, rebuilt))
                    throw new Exception($"seed {seed}: replay mismatch {GameSerialization.StateHash(eng.State)} vs {GameSerialization.StateHash(rebuilt)}");
            }
            if (cz != null)
            {
                cz.Games++;
                var czCasts = eng.Log.OfType<SpellCastEvent>().Where(e => e.FromCommandZone).ToList();
                if (czCasts.Count > 0) cz.Cast++;
                if (eng.Log.OfType<DecisionLoggedEvent>().Select(e => e.Request).OfType<ManaPaymentRequest>()
                    .Any(q => CommandZoneTests.CommanderIds.Contains(q.DefinitionId) && q.Cost.Total > (cardDb.Get(q.DefinitionId).Cost ?? ManaCost.Zero).Total)) cz.Tax++;
                if (eng.Log.OfType<ObjectMovedZoneEvent>().Any(e => e.Reason.StartsWith("704.6d"))) cz.Ret704_6d++;
                if (eng.Log.OfType<ReplacementAppliedEvent>().Any(e => e.Kind == ReplacementEngine.CommanderReturnKind)) cz.Ret903_9b++;
                if (eng.Log.OfType<CommanderReturnDeclinedEvent>().Any()) cz.Declined++;
                if (eng.Log.OfType<PlayerLostEvent>().Any(e => e.Reason.StartsWith("704.6c"))) cz.Damage21++;
            }
            if (reach != null)
            {
                reach.Games++;
                reach.Actions += eng.Log.Count(e => e is DecisionLoggedEvent); // an action: one answered decision
                if (eng.Log.Count >= LogCap) reach.CappedSeeds.Add(seed);
                if (seen.Pause) reach.Pause++;
                if (seen.Resume) reach.Resume++;
                if (eng.Log.Any(e => e is CopiedEvent or SpellCopiedEvent)) reach.Copy++;
                if (eng.Log.Any(e => e is TokenCreatedEvent)) reach.Token++;
                if (eng.Log.Any(e => e is ContinuousCreatedEvent)) reach.LayerStatic++;
                if (exampleSet.Count > 0 && eng.Log.Any(e => e is SpellCastEvent sc && exampleSet.Contains(sc.DefinitionId))) reach.ExamplePlayed++;
                var actIds = eng.Log.OfType<AbilityActivatedEvent>().Select(e => e.Item.StackId).ToHashSet();
                if (actIds.Count > 0) reach.AbilityActivated++;
                if (eng.Log.Any(e => e is SpellResolvedEvent sr && actIds.Contains(sr.StackId) && sr.Outcome != SpellOutcome.Fizzle)) reach.AbilityResolved++;
                if (eng.Log.Any(e => e is SpellResolvedEvent sr && actIds.Contains(sr.StackId) && sr.Outcome == SpellOutcome.Fizzle)) reach.AbilityFizzled++;
                if (seen.ActPause) reach.ActivationPaused++;
                var wards = eng.Log.OfType<TriggerPlacedEvent>().Where(e => e.Pump?.List is { Length: 1 } l && l[0].Effect == CardEffect.CounterStackItem).Select(e => e.StackId).ToHashSet(); // 702.21a
                var wardsCountering = eng.Log.OfType<SpellResolvedEvent>().Where(e => e.Outcome == SpellOutcome.Counter && wards.Contains(e.StackId)).Select(e => e.StackId).ToHashSet();
                reach.WardCountered += wardsCountering.Count;
                reach.WardPaid += eng.Log.OfType<DecisionLoggedEvent>().Count(e => e is { Request: OptionalEffectRequest { Cost: not null } wq, Response: OptionalEffectResponse { Use: true } } && wards.Contains(wq.SourceStackId) && !wardsCountering.Contains(wq.SourceStackId));
                if (sawStolen) reach.Stolen++;                                                                    // 0.3.9 sweep
                if (eng.Log.Any(e => e is ReplacementAppliedEvent ra && ra.ReplacementId < 0)) reach.EnterMod++;   // 0.3.10 C1: a self entry applied
                if (eng.Log.Any(e => e is DecisionLoggedEvent dl && dl.Request is ReplacementOrderRequest rr && rr.CandidateReplacementIds.Any(x => x < 0))) reach.EnterModPaused++;
                if (eng.Log.Any(e => e is ManaAbilityActivatedEvent)) reach.ManaAbilityGeneric++;
                if (eng.Log.Any(e => e is DecisionLoggedEvent dl && dl.Response is PriorityActionResponse { Action: PriorityActionType.ActivateManaAbility, AbilityIndex: 1 } mr
                    && dl.Request is PriorityActionRequest mq && mq.Available.Any(a => a.CardObjectId == mr.CardObjectId && a.DefinitionId == HTests.PlateauId))) reach.TwoTypeLandMana++; // 0.3.15 H1
                if (eng.Log.Any(e => e is DecisionLoggedEvent { Request: SearchLibraryRequest })) reach.SearchAnswered++; // 0.3.16 I
                if (eng.Log.Any(e => e is DiceRolledEvent)) reach.DiceRolled++;                                                       // 0.3.30
                if (eng.Log.Any(e => e is TriggerQueuedEvent tq && tq.Trigger.TriggerName.EndsWith(" roll", StringComparison.Ordinal))) reach.RollTrigger++;
                foreach (var oe in eng.Log.OfType<DecisionLoggedEvent>().Select(e => e.Response).OfType<OptionalEffectResponse>()) // 0.3.29
                    if (oe.Use) reach.OptionalYes++; else reach.OptionalNo++;
                // 0.3.21: a payment request whose total is below / above the printed cost (untargeted spells).
                var mprs = eng.Log.OfType<DecisionLoggedEvent>().Select(e => e.Request).OfType<ManaPaymentRequest>()
                    .Select(q => (q.Cost, Def: cardDb.Get(q.DefinitionId))).Where(x => x.Def.TargetsRequired == 0).ToList();
                if (mprs.Any(x => x.Cost.Total < (x.Def.Cost ?? ManaCost.Zero).Total)) reach.CostReduced++;
                if (mprs.Any(x => x.Cost.Total > (x.Def.Cost ?? ManaCost.Zero).Total)) reach.CostIncreased++;
                // 0.3.22: a counted self reduction below the printed cost; an activation priced below its printed mana (Mauler's
                // discount on an equip aimed at it: Equip {1} at a Mauler is {0}).
                if (mprs.Any(x => x.Def.SelfCostModifier is { Per: not null } or { TotalManaValue: not null } && x.Cost.Total < (x.Def.Cost ?? ManaCost.Zero).Total)) reach.CostCounted++;
                var maulers = eng.Log.OfType<ObjectMovedZoneEvent>().Where(e => e.NewObject.DefinitionId == "dwarven_mauler").Select(e => e.NewObject.Id).ToHashSet();
                if (eng.Log.OfType<AbilityActivatedEvent>().Any(a => a.Item.DefinitionId == "t_sword" && a.Item.Targets.Any(t => maulers.Contains(t.Id)))) reach.AbilityCostReduced++;
                if (eng.Log.Any(e => e is ContinuousCreatedEvent cc && cc.Effect.Origin == "resolution")) reach.LockedEffect++;
                if (eng.Log.Any(e => e is AttachedEvent a && a.Reason == "equip")) reach.Attached++;          // 0.3.5 AE
                if (eng.Log.Any(e => e is AttachedEvent a && a.Reason == "sba 704.5n")) reach.Sba704_5n++;
                if (eng.Log.Any(e => e is TriggerQueuedEvent q && q.Trigger.TriggerName.Contains("(watcher"))) reach.Watcher++;          // 0.3.7 E1
                if (eng.Log.Any(e => e is TriggerQueuedEvent q && q.Trigger.TriggerName.Contains("one or more)"))) reach.OneOrMore++;     // 0.3.7 E1
                if (eng.Log.Any(e => e is TriggerQueuedEvent q && q.Trigger.TriggerName.Contains("attacks (watcher"))) reach.AttackWatcher++;        // 0.3.8 E2
                if (eng.Log.Any(e => e is TriggerQueuedEvent q && q.Trigger.TriggerName.Contains("deals combat damage (watcher"))) reach.DamageWatcher++; // 0.3.8 E2  // printed; no floor (needs a type-removing static)
            }
    }


    /// <summary>What the random decision loop saw (616.1 pause, resume, a pause inside an activation).</summary>
    public sealed class LoopSeen { public bool Pause, Resume, ActPause; }

    /// <summary>The fuzz's random legal decision for <paramref name="pend"/>, drawing only from <paramref name="rng"/> (0.3.31 slice 6:
    /// extracted unchanged from RunOneManaAwareSeed so the four-deck game drives the same loop; the 1000 games' draws are unchanged).</summary>
    /// <summary>0.3.40 (ruling 0848ff3, amending ruling d4d8d32-treasure-cancel item 9): the number of casts the random agent
    /// cancelled because the engine refused every target (Q1: a target that raises the total past what can be made). Printed by
    /// the 1000-game fuzz.</summary>
    internal static int FuzzTargetCancels;

    /// <summary>A cast's target, as the random agent picks it: one random option (the draw every game made before 0.3.40); when the
    /// engine refuses it, the other options in random order; when every one is refused, CancelResponse, the only cancel the random
    /// agent sends. Extra random draws happen only after a refusal, so a game with none is unchanged.</summary>
    internal static SubmitResult AnswerCastTargets(GameEngine eng, TargetSelectionRequest tr, Random rng)
    {
        if (tr.Min is int mn && tr.Max is int mx) // 0.3.49 (PlayerApi 1.8.0): any number of targets: a random count of different options
        {
            var pick = tr.Options.OrderBy(_ => rng.Next()).Take(rng.Next(mn, mx + 1)).Select(o => new Target(o.Type, o.Id)).ToImmutableArray();
            var ra = eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, tr.PlayerIndex, pick));
            if (ra.Ok) return ra;
            FuzzTargetCancels++;
            return eng.SubmitDecision(new CancelResponse(tr.RequestId, tr.PlayerIndex));
        }
        var first = tr.Options[rng.Next(tr.Options.Length)];
        var r = eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, tr.PlayerIndex, ImmutableArray.Create(new Target(first.Type, first.Id))));
        if (r.Ok) return r;
        foreach (var opt in tr.Options.Where(o => o != first).OrderBy(_ => rng.Next()).ToList())
        {
            r = eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, tr.PlayerIndex, ImmutableArray.Create(new Target(opt.Type, opt.Id))));
            if (r.Ok) return r;
        }
        FuzzTargetCancels++;
        return eng.SubmitDecision(new CancelResponse(tr.RequestId, tr.PlayerIndex));
    }

    /// <summary>0.3.48 (O-50): an activation's target as the random agent picks it, the same way as AnswerCastTargets (a trigger's target
    /// is never refused for its price): one random option; when refused, the others in random order; when all are, CancelResponse.</summary>
    /// <summary>A seeded choice of Count objects, or sometimes (D108) of as few as may be chosen; that draw is made only where the two differ.</summary>
    internal static ImmutableArray<int> AnyObjects(ChooseObjectsRequest q, Random rng) => q.Options.OrderBy(_ => rng.Next()).Take(q.Min is int least && rng.Next(3) == 0 ? least : q.Count).ToImmutableArray();
    /// <summary>D108 (508.1c-d): what is too much at a planeswalker with MaxAttackers stays home; with too few of the creatures that must attack, the engine's own suggestion.</summary>
    private static List<AttackAssignment> WithinLimits(DeclareAttackersRequest q, List<AttackAssignment> asg)
    {
        var most = q.LegalAttackers.SelectMany(o => o.Planeswalkers ?? ImmutableArray<AttackablePlaneswalker>.Empty).Where(w => w.MaxAttackers != null).GroupBy(w => w.ObjectId).ToDictionary(g => g.Key, g => g.First().MaxAttackers!.Value);
        if (most.Count > 0) asg = asg.GroupBy(a => a.PlaneswalkerId).SelectMany(g => g.Key is int w && most.TryGetValue(w, out int n) ? g.Take(n) : g).ToList();
        return q.MustAttackTogether is { } m && asg.Count(a => m.Creatures.Contains(a.AttackerId)) < m.Count ? q.Suggested!.Value.ToList() : asg;
    }
    internal static SubmitResult AnswerAbilityTargets(GameEngine eng, AbilityTargetsRequest atr, Random rng)
    {
        if (atr.Min == 0 && atr.Cancelable && rng.Next(4) == 0) return eng.SubmitDecision(new AbilityTargetsResponse(atr.RequestId, atr.PlayerIndex, ImmutableArray<Target>.Empty)); // D108 (115.6)
        var first = atr.Options[rng.Next(atr.Options.Length)];
        var r = eng.SubmitDecision(new AbilityTargetsResponse(atr.RequestId, atr.PlayerIndex, ImmutableArray.Create(new Target(first.Type, first.Id))));
        if (r.Ok || atr.TriggerId != null) return r;
        foreach (var opt in atr.Options.Where(o => o != first).OrderBy(_ => rng.Next()).ToList())
        {
            r = eng.SubmitDecision(new AbilityTargetsResponse(atr.RequestId, atr.PlayerIndex, ImmutableArray.Create(new Target(opt.Type, opt.Id))));
            if (r.Ok) return r;
        }
        FuzzTargetCancels++;
        return eng.SubmitDecision(new CancelResponse(atr.RequestId, atr.PlayerIndex));
    }

    public static void RandomDecision(GameEngine eng, DecisionRequest pend, Random rng, ulong seed, LoopSeen seen)
    {
        if (eng.StagedCastIsFree && pend.Cancelable && rng.Next(8) == 0) // D100: a free cast is sometimes taken back (it asks again, so never for ever)
        {
            var r = eng.SubmitDecision(new CancelResponse(pend.RequestId, pend.PlayerIndex));
            if (!r.Ok) throw new Exception($"seed {seed}: cancel of a free cast: {r.Rejection}");
            return;
        }
        switch (pend)
        {
            case MulliganRequest mr:
                {
                    bool keep = rng.NextDouble() < 0.7 || eng.State.Players[mr.PlayerIndex].MulligansTaken >= 2;
                    var r = eng.SubmitDecision(new MulliganResponse(mr.RequestId, mr.PlayerIndex, keep));
                    if (!r.Ok) throw new Exception($"seed {seed}: mulligan: {r.Rejection}");
                    break;
                }
            case BottomCardsRequest br:
                {
                    var s = br.HandCardIds.OrderBy(_ => rng.Next()).Take(br.CountToBottom).ToImmutableArray();
                    var r = eng.SubmitDecision(new BottomCardsResponse(br.RequestId, br.PlayerIndex, s));
                    if (!r.Ok) throw new Exception($"seed {seed}: bottom: {r.Rejection}");
                    break;
                }
            case PriorityActionRequest pr:
                {
                    // Mana-aware: filter CastSpell to payable only.
                    var mana = eng.State.Players[pr.PlayerIndex].Mana;
                    var payable = new List<AvailableAction> { pr.Available[0] }; // pass always
                    foreach (var a in pr.Available.Skip(1))
                    {
                        // 0.3.32 (ruling f6653ff item 3): an activation offered only because a mana plan pays it is skipped, so the
                        // list the bot draws from (and every game) is what it was before.
                        if (a.Type == PriorityActionType.ActivateAbility && !a.Payable) continue;
                        if (a.Type == PriorityActionType.CastSpell)
                        {
                            if (!eng.State.Objects.TryGetValue(a.CardObjectId, out var ho)) continue;
                            if (!CastWaysTests.PoolPays(eng, pr.PlayerIndex, a.CardObjectId, mana)) continue; // skip unpayable (no cancel-cast in Phase 1); D101: by any way
                        }
                        else if (a.Type == PriorityActionType.CastAdventure)
                        {
                            // 0.3.31 slice 6 (four-deck seed 7): an Adventure is priced by its own definition (716.3a); unfiltered, the
                            // bot cast Concerted Care with an empty pool. The fuzz pool has no Adventure card: the 1000 games never come here.
                            var adv = eng.Cards.Get(a.DefinitionId);
                            var cost = Costs.SpellTotal(eng.State, eng.Cards, pr.PlayerIndex, adv, ImmutableArray<Target>.Empty);
                            if (!mana.CanPay(cost)) continue;
                        }
                        payable.Add(a);
                    }
                    // D119: a player whose prepare spell waits seldom passes in their main phase, and casts it once the pool pays it (seldom four lands otherwise). No other game has a copy in exile, so their draws are the same.
                    bool waits = pr.PlayerIndex == eng.State.ActivePlayer && eng.State.Step is TurnStep.Main1 or TurnStep.Main2 && eng.State.Exile.Any(x => eng.State.Objects[x].IsCopy && Prepared.Of(x, eng.State) is { } pp && EffectHooks.DerivedController(pp, eng.State, eng.Cards) == pr.PlayerIndex);
                    AvailableAction? relic = waits ? payable.Find(a => a.Type == PriorityActionType.CastSpell && eng.State.Objects[a.CardObjectId].Zone == Zone.Exile && eng.State.Objects[a.CardObjectId].IsCopy) : null;
                    AvailableAction pick = relic ?? (payable.Count <= 1 || rng.NextDouble() < (waits ? 0.1 : 0.35)
                        ? payable[0]
                        : payable[1 + rng.Next(payable.Count - 1)]);
                    PriorityActionResponse resp = pick.Type == PriorityActionType.Pass
                        ? new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass)
                        : new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, pick.Type, pick.CardObjectId, pick.AbilityIndex);
                    var r = eng.SubmitDecision(resp);
                    if (!r.Ok) throw new Exception($"seed {seed}: priority {pick.Type}: {r.Rejection}");
                    break;
                }
            case TargetSelectionRequest tr:
                {
                    var r = AnswerCastTargets(eng, tr, rng);
                    if (!r.Ok) throw new Exception($"seed {seed}: targets: {r.Rejection}");
                    break;
                }
            case ManaPaymentRequest mr2:
                {
                    var r = eng.SubmitDecision(new ManaPaymentResponse(mr2.RequestId, mr2.PlayerIndex, null));
                    if (!r.Ok) throw new Exception($"seed {seed}: mana (should be payable): {r.Rejection}");
                    break;
                }
            case TriggerOrderRequest tor:
                {
                    var order = tor.TriggerIds.OrderBy(_ => rng.Next()).ToImmutableArray();
                    var r = eng.SubmitDecision(new TriggerOrderResponse(tor.RequestId, tor.PlayerIndex, order));
                    if (!r.Ok) throw new Exception($"seed {seed}: order: {r.Rejection}");
                    break;
                }
            case EntryChoiceRequest ecr2:
                {
                    var r = eng.SubmitDecision(new EntryChoiceResponse(ecr2.RequestId, ecr2.PlayerIndex, ecr2.EntryKind == "creatureType" ? SeededWord(eng, ecr2.PlayerIndex, ecr2.Options, rng) : TestHelpers.EntryPick(ecr2, rng)));
                    if (!r.Ok) throw new Exception($"seed {seed}: entry choice: {r.Rejection}");
                    break;
                }
            case ReplacementOrderRequest ror2:
                {
                    seen.Pause = true;
                    if (eng.StagedActivationRemainderStackId != null) seen.ActPause = true; // 616.1 pause inside an activation (B1)
                    var order = ror2.CandidateReplacementIds.OrderBy(_ => rng.Next()).ToImmutableArray();
                    var r = eng.SubmitDecision(new ReplacementOrderResponse(ror2.RequestId, ror2.PlayerIndex, order));
                    if (!r.Ok) throw new Exception($"seed {seed}: replacement order: {r.Rejection}");
                    seen.Resume = true;
                    break;
                }
            case ChooseCopyTargetsRequest ccr2:
                {
                    var picks = LeaveTests.CopyPicks(eng, ccr2, rng); // empty = keep the old targets (ruling 2d60a72 F4)
                    var r = eng.SubmitDecision(new ChooseCopyTargetsResponse(ccr2.RequestId, ccr2.PlayerIndex, picks));
                    if (!r.Ok) throw new Exception($"seed {seed}: choose-copy: {r.Rejection}");
                    break;
                }
            case AbilityTargetsRequest atr:
                {
                    if (atr.Options.IsEmpty) throw new Exception($"seed {seed}: ability target request with no options.");
                    var r = AnswerAbilityTargets(eng, atr, rng); // 0.3.48 (O-50): a refused (unaffordable) target is retried, as a cast's
                    if (!r.Ok) throw new Exception($"seed {seed}: ability target rejected: {r.Rejection}");
                    break;
                }
            case ChooseModesRequest or GiftRequest or ChooseXRequest: // D95: any modes that can be chosen; anyone, or nobody; D96: any X up to 8
                {
                    var r = eng.SubmitDecision(eng.Pending is ChooseModesRequest md ? ModesTests.AnyModes(md, rng) : eng.Pending is ChooseXRequest xq ? XCostTests.AnyX(xq, rng) : ModesTests.AnyGift((GiftRequest)eng.Pending!, rng));
                    if (!r.Ok) throw new Exception($"seed {seed}: modes or gift rejected: {r.Rejection}");
                    break;
                }
            case AlternativeCostRequest alt: // E9a: any affordable way
                {
                    var ways = Enumerable.Range(0, alt.Options.Length).Where(i => alt.Options[i].Affordable).ToList();
                    var r = eng.SubmitDecision(new AlternativeCostResponse(alt.RequestId, alt.PlayerIndex, ways[rng.Next(ways.Count)]));
                    if (!r.Ok) throw new Exception($"seed {seed}: alternative cost rejected: {r.Rejection}");
                    break;
                }
            case AbilityCostChoiceRequest acr:
                {
                    var r = eng.SubmitDecision(new AbilityCostChoiceResponse(acr.RequestId, acr.PlayerIndex, rng.Next(acr.Options.Length)));
                    if (!r.Ok) throw new Exception($"seed {seed}: ability cost choice rejected: {r.Rejection}");
                    break;
                }
            case AbilityManaPaymentRequest amr:
                {
                    var r = eng.SubmitDecision(new AbilityManaPaymentResponse(amr.RequestId, amr.PlayerIndex, rng.Next(amr.Options.Length)));
                    if (!r.Ok) throw new Exception($"seed {seed}: ability mana rejected: {r.Rejection}");
                    break;
                }
            case ManaSourcesRequest msq: // 0.3.34 (601.2g): a seeded choice of sources
                {
                    var r = eng.SubmitDecision(ManaSourcesBot.Respond(msq, rng));
                    if (!r.Ok) throw new Exception($"seed {seed}: mana sources: {r.Rejection}");
                    break;
                }
            case ChooseManaMixRequest mxq: // D102
                {
                    var r = eng.SubmitDecision(ManaMixTests.AnyMix(mxq, rng));
                    if (!r.Ok) throw new Exception($"seed {seed}: mana mix: {r.Rejection}");
                    break;
                }
            case ManaChoiceRequest mcq:
                {
                    var r = eng.SubmitDecision(new ManaChoiceResponse(mcq.RequestId, mcq.PlayerIndex, rng.Next(mcq.Options.Length)));
                    if (!r.Ok) throw new Exception($"seed {seed}: mana choice: {r.Rejection}");
                    break;
                }
            case ChooseSourceRequest csq:
                {
                    var r = eng.SubmitDecision(new ChooseSourceResponse(csq.RequestId, csq.PlayerIndex, csq.Options[rng.Next(csq.Options.Length)]));
                    if (!r.Ok) throw new Exception($"seed {seed}: source choice: {r.Rejection}");
                    break;
                }
            case AttackCostRequest acq: // 0.3.42 (D77): pay with the suggested sources, or take the attack back one time in eight
                {
                    var r = eng.SubmitDecision(AttackCostBot.Respond(acq, rng));
                    if (!r.Ok) throw new Exception($"seed {seed}: attack cost: {r.Rejection}");
                    break;
                }
            case OptionalEffectRequest oeq: // 0.3.29: "you may", yes three times in four
                {
                    var r = eng.SubmitDecision(new OptionalEffectResponse(oeq.RequestId, oeq.PlayerIndex, rng.NextDouble() < 0.75));
                    if (!r.Ok) throw new Exception($"seed {seed}: optional effect: {r.Rejection}");
                    break;
                }
            case CommanderZoneChoiceRequest czq: // CZ: 704.6d and 903.9b, yes three times in four
                {
                    var r = eng.SubmitDecision(new CommanderZoneChoiceResponse(czq.RequestId, czq.PlayerIndex, rng.NextDouble() < 0.75));
                    if (!r.Ok) throw new Exception($"seed {seed}: commander choice: {r.Rejection}");
                    break;
                }
            case SearchLibraryRequest or ArrangeLibraryTopRequest or AssignFoundCardsRequest: // I
                {
                    var r = eng.SubmitDecision(SearchBot.Respond(eng.Pending, rng)!);
                    if (!r.Ok) throw new Exception($"seed {seed}: search answer: {r.Rejection}");
                    break;
                }
            case DiscardRequest dr:
                {
                    var disc = dr.HandCardIds.OrderBy(_ => rng.Next()).Take(dr.CountToDiscard).ToImmutableArray();
                    var r = eng.SubmitDecision(new DiscardResponse(dr.RequestId, dr.PlayerIndex, disc));
                    if (!r.Ok) throw new Exception($"seed {seed}: discard: {r.Rejection}");
                    break;
                }
            case DeclareAttackersRequest dar:
                {
                    var asg = new List<AttackAssignment>();
                    foreach (var o in dar.LegalAttackers)
                    {
                        if (o.CanAttackPlayerIndices.IsEmpty) continue;
                        AttackAssignment At(int walker) => new(o.CreatureId, o.Planeswalkers!.Value.First(w => w.ObjectId == walker).Defender) { PlaneswalkerId = walker }; // D107 (508.1b): drawn for only where there is one
                        if (o.MustAttack is { } must) { int i = rng.Next(must.Length + (o.MustAttackPlaneswalkers?.Length ?? 0)); asg.Add(i < must.Length ? new AttackAssignment(o.CreatureId, must[i]) : At(o.MustAttackPlaneswalkers!.Value[i - must.Length])); continue; } // D105 (508.1d)
                        if (o.Planeswalkers is { } ws && rng.NextDouble() < 0.4) { asg.Add(At(ws[rng.Next(ws.Length)].ObjectId)); continue; }
                        if (rng.NextDouble() < 0.5)
                            asg.Add(new AttackAssignment(o.CreatureId,
                                o.CanAttackPlayerIndices[rng.Next(o.CanAttackPlayerIndices.Length)]));
                    }
                    var r = AttackCostBot.Declare(eng, dar, WithinLimits(dar, asg).ToImmutableArray()); // 0.3.42: an attack no one can pay for is declared empty
                    if (!r.Ok) throw new Exception($"seed {seed}: attackers: {r.Rejection}");
                    break;
                }
            case DeclareBlockersRequest dbr:
                {
                    OnBlockersRequest?.Invoke(eng, dbr); // 0.3.41: the menace-diff proof's seam (test-only; null in the suite)
                    var asg = new List<BlockAssignment>();
                    foreach (var o in dbr.LegalBlockers)
                    {
                        if (o.CanBlockAttackerIds.IsEmpty) continue;
                        if (rng.NextDouble() < 0.5)
                            asg.Add(new BlockAssignment(o.CreatureId,
                                o.CanBlockAttackerIds[rng.Next(o.CanBlockAttackerIds.Length)]));
                    }
                    var r = eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex, asg.ToImmutableArray()));
                    // Menace (702.111): exactly one blocker is illegal when fixable — add one and retry.
                    int tries = 0;
                    while (!r.Ok && r.Rejection != null && r.Rejection.Reason.Contains("menace") && tries++ < 5)
                    {
                        if (!TryFixMenace(eng, dbr, asg)) break;
                        r = eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex, asg.ToImmutableArray()));
                    }
                    if (!r.Ok)
                    {
                        // Empty is always legal (no evasion/menace violation possible) unless a block requirement binds (509.1c, 0.3.42):
                        // then the engine's suggested declaration, which obeys the most that can be obeyed.
                        r = eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex, dbr.Suggested ?? ImmutableArray<BlockAssignment>.Empty));
                        if (!r.Ok) throw new Exception($"seed {seed}: even empty block rejected: {r.Rejection}");
                    }
                    break;
                }
            case OrderBlockersRequest obr:
                {
                    var perm = obr.BlockerIds.OrderBy(_ => rng.Next()).ToImmutableArray();
                    var r = eng.SubmitDecision(new OrderBlockersResponse(obr.RequestId, obr.PlayerIndex, perm));
                    if (!r.Ok) throw new Exception($"seed {seed}: order: {r.Rejection}");
                    break;
                }
            case FreeCastRequest fcq: // D100
                {
                    var r = eng.SubmitDecision(CastFreeTests.AnyFree(fcq, rng));
                    if (!r.Ok) throw new Exception($"seed {seed}: free cast: {r.Rejection}");
                    break;
                }
            case ScryRequest scq: // 0.3.50
                {
                    var mix = scq.Cards.OrderBy(_ => rng.Next()).ToImmutableArray();
                    int k = rng.Next(mix.Length + 1);
                    var r = eng.SubmitDecision(new ScryResponse(scq.RequestId, scq.PlayerIndex, mix.Take(k).ToImmutableArray(), mix.Skip(k).ToImmutableArray()));
                    if (!r.Ok) throw new Exception($"seed {seed}: scry rejected: {r.Rejection}");
                    break;
                }
                case ProliferateRequest plr: // E9b: a seeded subset
                    {
                        var pr1 = eng.SubmitDecision(new ProliferateResponse(plr.RequestId, plr.PlayerIndex, plr.Permanents.Where(_ => rng.Next(2) == 0).ToImmutableArray(), plr.Players.Where(_ => rng.Next(2) == 0).ToImmutableArray()));
                        if (!pr1.Ok) throw new Exception("Proliferate: " + pr1.Rejection?.Reason); break;
                    }
                case LibraryLookRequest { Groups: not null } rlr: // D96: a seeded legal choice
                    { var rl = eng.SubmitDecision(XCostTests.AnyTake(rlr, rng)); if (!rl.Ok) throw new Exception("reveal and choose: " + rl.Rejection?.Reason); break; }
                case LibraryLookRequest llr: // E8b: a seeded take, else a seeded graveyard
                    {
                        var tk = llr.Least == 1 ? ImmutableArray.Create(llr.Eligible[rng.Next(llr.Eligible.Length)]) : rng.Next(2) == 0 ? llr.Eligible.Take(1).ToImmutableArray() : ImmutableArray<int>.Empty; // D110: hideaway takes one
                        var lr = eng.SubmitDecision(new LibraryLookResponse(llr.RequestId, llr.PlayerIndex, tk, llr.MayGraveyard && tk.IsEmpty && rng.Next(2) == 0 ? llr.Cards : ImmutableArray<int>.Empty));
                        if (!lr.Ok) throw new Exception("LibraryLook: " + lr.Rejection?.Reason); break;
                    }
                case ChooseWordRequest cwr: // E8b: a seeded word
                    { var wr = eng.SubmitDecision(new ChooseWordResponse(cwr.RequestId, cwr.PlayerIndex, SeededWord(eng, cwr.PlayerIndex, cwr.Options, rng))); if (!wr.Ok) throw new Exception("ChooseWord: " + wr.Rejection?.Reason); break; }
            case ChooseObjectsRequest cor: // 0.3.48
                {
                    var r = eng.SubmitDecision(new ChooseObjectsResponse(cor.RequestId, cor.PlayerIndex, AnyObjects(cor, rng)));
                    if (!r.Ok) throw new Exception($"seed {seed}: choose objects rejected: {r.Rejection}");
                    break;
                }
            default:
                throw new Exception($"seed {seed}: unknown request {pend.GetType().Name}");
        }
    }

    [MtgTest]
    public static void Test_Fuzz_1000SeededRandomGames_CompleteWithoutIllegalState()
    {
        // NOTE: RunRandomGame currently throws on agent-chosen unpayable casts (no cancel-cast in
        // Phase 1 protocol). To keep the 1,000-game bar meaningful without a harness flaw, the
        // priority picker below is mana-aware: it only picks CastSpell when CanPay holds.
        // We reimplement the priority branch here instead of using RunRandomGame's naive picker.
        // Seeds 0–999: the same range as every logged fuzz run before 0.2.17
        // (the harness chunks of RunSeedRangeJson), so seed 0 is covered.
        // 0.2.18 slice A: the spell pool also holds every supported contract/examples card
        // (a SKIP when the folder is absent; CI fails on it), and the run must reach each
        // commit-path feature (floors > 0, real numbers printed as FUZZ-REACH).
        if (ExamplePool() == null)
            throw new SkipException("contract/examples not on disk; fuzz ran without the example pool");
        var reach = new Reach();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        FuzzTargetCancels = 0;
        for (ulong seed = 0; seed < 1000; seed++)
        {
            try { RunOneManaAwareSeed(seed, reach); }
            catch (Exception ex) when (!ex.Message.StartsWith("seed ")) { throw new Exception($"seed {seed}: {ex.Message}", ex); }
        }
        Console.WriteLine($"FUZZ-TARGET-CANCELS {FuzzTargetCancels} (0.3.40: casts cancelled after every target was refused)");
        Console.WriteLine(reach + $" poolExamples={ExamplePool()!.Value.exampleIds.Length} skippedExamples={ExamplePool()!.Value.skipped} secs={sw.Elapsed.TotalSeconds:F1}");
        CheckReachFloors(reach);
    }

    /// <summary>The reach floors of the 1000 games, on one run's totals (the test above) or on the merged totals of CI's games jobs (FuzzShards.cs).</summary>
    internal static void CheckReachFloors(Reach reach)
    {
        var zero = new List<string>();
        if (reach.ConvokeCasts == 0) zero.Add("convokeCast"); if (reach.ConvokeMixed == 0) zero.Add("convokeAndMana"); if (reach.PathScries == 0) zero.Add("spentManaTrigger"); // D97
        foreach (var (n, what) in new[] { (reach.BecamePrepared, "becamePrepared"), (reach.PreparedCast, "preparedCast"), (reach.PreparedUnused, "preparedUnused"), (reach.RelicTokens, "relicTokens"), (reach.ChapterOne, "chapterOne"), (reach.ChapterTwo, "chapterTwo"), (reach.ChapterThree, "chapterThree"), (reach.ChapterFour, "chapterFour"), (reach.SagasSacrificed, "sagasSacrificed"), (reach.TaxedAttacks, "taxedAttacks"), (reach.ExileLands, "landFromExile"), (reach.ExileSpells, "spellFromExile"), (reach.ExileEnded, "exilePermissionEnded"), (reach.SiegeKhans, "siegeKhans"), (reach.SiegeDragons, "siegeDragons"), (reach.HawkDamage, "dragonhawkDamage"), (reach.XPaid, "resolutionXPaid"), (reach.XPaidZero, "resolutionXZero"), (reach.XDeclined, "resolutionXDeclined"), (reach.BannerMoved, "kondasBannerAttached"), (reach.BannerCounted, "bannerOfKinshipCounted"), (reach.RiotCounters, "riotCounter"), (reach.RiotHaste, "riotHaste"), (reach.Trained, "trained"), (reach.MaulerTriggers, "maulerTriggered"), (reach.KeptFromCounter, "notCountered"), (reach.WalkersCast, "planeswalkerCast"), (reach.TopCast, "castFromTop"), (reach.TopExiled, "exiledByForge"), (reach.CardsHidden, "hidden"), (reach.HiddenCast, "castFromUnderABridge"), (reach.HiddenLand, "landFromUnderABridge"), (reach.MonarchMade, "monarchMade"), (reach.MonarchMoved, "monarchMovedByDamage"), (reach.MonarchDrew, "monarchDrew"), (reach.FinalityExiled, "exiledByFinality"), (reach.SmallFromGraveyard, "castFromGraveyardByAStatic"), (reach.SneakPaid, "sneakPaid"), (reach.SneakedIn, "sneakedIn"), (reach.LeftBehindExiled, "leftBehindExiled"), (reach.TriggersCopied, "triggerCopied"), (reach.TargetsChanged, "targetsChanged"), (reach.RolledCopies, "copiedAfterARoll"), (reach.AttackersBarred, "keptFromAPlayer"), (reach.OwnMustAttack, "mustAttackUngoaded"), (reach.LoyaltyUp, "loyaltyUp"), (reach.LoyaltyZero, "loyaltyZero"), (reach.LoyaltyDown, "loyaltyDown"), (reach.WalkersAttacked, "planeswalkerAttacked"), (reach.WalkerCombatDamage, "planeswalkerCombatDamage"), (reach.WalkerOtherDamage, "planeswalkerOtherDamage"), (reach.WalkersGoneByDamage, "planeswalkerGoneByDamage"), (reach.WalkersGoneByCost, "planeswalkerGoneByCost"), (reach.OwnersReturns, "ownersEndStepReturn"), (reach.KeptEach, "keptForEachPlayer"), (reach.ClassLevel2, "classLevel2"), (reach.ClassLevel3, "classLevel3"), (reach.DiceIgnored, "dieIgnored"), (reach.PutBeneath, "putBeneathTopX"), (reach.NoTargets, "upToOneNone"), (reach.EachChose, "eachPlayerChose"), (reach.EachDeclined, "eachPlayerDeclined"), (reach.Goaded, "goaded"), (reach.ForcedAttacks, "forcedAttack"), (reach.WithheldDamage, "noCombatDamage"), (reach.UnblockedDeclined, "unblockedDeclined"), (reach.AxesAttached, "axeAttached"), (reach.EquippedStrikes, "equippedAttackersStrike"), (reach.HelmCopies, "helmOfTheHostCopies"), (reach.CadricCopies, "cadricCopies"), (reach.CadricDeclined, "cadricDeclined"), (reach.MadeSacrificed, "madeTokenSacrificed"), (reach.FreeMade, "freeCastMade"), (reach.FreeDeclined, "freeCastDeclined"), (reach.FreeTakenBack, "freeCastTakenBack"), (reach.FreeExtraCost, "freeCastWithAdditionalCost") }) if (n == 0) zero.Add(what); // D99
        if (reach.AuraEntered == 0) zero.Add("auraEntered"); if (reach.Sba704_5m == 0) zero.Add("sba704_5m"); if (reach.AuraAsked == 0) zero.Add("auraAskedOnReturn"); // D98
        if (reach.Pause == 0) zero.Add("appendReplaced>=2cand");
        if (reach.Resume == 0) zero.Add("pausedResume");
        if (reach.Copy == 0) zero.Add("copy");
        if (reach.Token == 0) zero.Add("token");
        if (reach.LayerStatic == 0) zero.Add("layerStatic");
        if (reach.ExamplePlayed == 0) zero.Add("exampleCardCast");
        if (reach.AbilityActivated == 0) zero.Add("abilityActivated");
        if (reach.AbilityResolved == 0) zero.Add("abilityResolved");
        if (reach.ActivationPaused == 0) zero.Add("activationPaused");
        if (reach.ManaAbilityGeneric == 0) zero.Add("manaAbilityGeneric");
        if (reach.LockedEffect == 0) zero.Add("lockedEffect");
        if (reach.Attached == 0) zero.Add("attached");
        if (reach.Watcher == 0) zero.Add("watcher");
        if (reach.OneOrMore == 0) zero.Add("oneOrMore");
        if (reach.AttackWatcher == 0) zero.Add("attackWatcher");
        if (reach.DamageWatcher == 0) zero.Add("damageWatcher");
        if (reach.Stolen == 0) zero.Add("stolen");
        if (reach.EnterMod == 0) zero.Add("enterMod");
        if (reach.EnterModPaused == 0) zero.Add("enterModPaused");
        if (reach.TwoTypeLandMana == 0) zero.Add("twoTypeLandMana");
        if (reach.SearchAnswered == 0) zero.Add("searchAnswered");
        if (reach.OptionalYes == 0) zero.Add("optionalYes"); // 0.3.29: both answers of "you may" are reached
        if (reach.OptionalNo == 0) zero.Add("optionalNo");
        if (reach.WardPaid == 0) zero.Add("wardPaid"); // 702.21a: a ward was paid, and a ward countered something
        if (reach.WardCountered == 0) zero.Add("wardCountered");
        if (reach.DiceRolled == 0) zero.Add("diceRolled"); // 0.3.30: a roll instruction was made, and a roll trigger was queued
        if (reach.RollTrigger == 0) zero.Add("rollTrigger");
        if (reach.CostReduced == 0) zero.Add("costReduced");
        if (reach.CostIncreased == 0) zero.Add("costIncreased");
        if (reach.CostCounted == 0) zero.Add("costCounted");
        if (reach.AbilityCostReduced == 0) zero.Add("abilityCostReduced");
        // 0.3.55: every shape card was cast or entered in some game.
        Console.WriteLine("FUZZ-SHAPES " + string.Join(" ", ShapeIds.Select(i => i[ShapePrefix.Length..] + "=" + reach.ShapesPlayed.GetValueOrDefault(i))));
        Console.WriteLine("FUZZ-SHAPES-USE " + string.Join(" ", ShapeIds.Select(i => $"{i[ShapePrefix.Length..]}={reach.ShapesCast.GetValueOrDefault(i)}/{reach.ShapesUsed.GetValueOrDefault(i)}"))); // casts/abilities used
        zero.AddRange(ShapeIds.Where(i => !reach.ShapesPlayed.ContainsKey(i)));
        zero.AddRange(ShapePool().Where(d => (d.Id.StartsWith(ShapePrefix + "e8b-", StringComparison.Ordinal) || d.Id.StartsWith(ShapePrefix + "e9a-", StringComparison.Ordinal) || d.Id.StartsWith(ShapePrefix + "e9b-", StringComparison.Ordinal) || d.Id.StartsWith(ShapePrefix + "e10-", StringComparison.Ordinal) || d.Id.StartsWith(WardShapes, StringComparison.Ordinal)
                || UsedSinceE10.Contains(d.Id))
            && HasUse(d) && !reach.ShapesUsed.ContainsKey(d.Id)).Select(d => d.Id + " never used"));
        zero.AddRange(ShapePool().Where(d => (d.RuleStatics?.Any(x => x.Node == "freeFirstEquip") == true) && !reach.ShapesFree.ContainsKey(d.Id)).Select(d => d.Id + " never gave a free equip")); // E9a
        if (reach.CappedSeeds.Count > Reach.MaxCapped) zero.Add($"capped games {reach.CappedSeeds.Count} > bound {Reach.MaxCapped}");
        if (zero.Count > 0) throw new Exception("fuzz reach floor failed (count 0): " + string.Join(", ", zero));
    }

    /// <summary>CZ (0.3.23, ruling 4a1c595 part A item 3, Q6): the command-zone arm, its own 200 seeds (the 1000 keep their bytes).
    /// Commanders from CommandZoneTests, 40 life, removal in every deck. Reach floors on every counter.</summary>
    [MtgTest]
    public static void Test_Fuzz_CommandZoneArm_200Games()
    {
        if (ExamplePool() == null) throw new SkipException("contract/examples not on disk; fuzz ran without the example pool");
        var cz = new CzReach();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (ulong seed = CzSeedBase; seed < CzSeedBase + 200; seed++)
        {
            try { RunOneManaAwareSeed(seed, null, cz); }
            catch (Exception ex) when (!ex.Message.StartsWith("seed ")) { throw new Exception($"seed {seed}: {ex.Message}", ex); }
        }
        Console.WriteLine(cz + $" secs={sw.Elapsed.TotalSeconds:F1}");
        var zero = new List<string>();
        if (cz.Cast == 0) zero.Add("cmdCast");
        if (cz.Tax == 0) zero.Add("cmdTax");
        if (cz.Ret704_6d == 0) zero.Add("ret704_6d");
        if (cz.Ret903_9b == 0) zero.Add("ret903_9b");
        if (cz.Declined == 0) zero.Add("cmdDeclined");
        if (cz.Damage21 == 0) zero.Add("cmdDamage21");
        if (zero.Count > 0) throw new Exception("command-zone fuzz reach floor failed (count 0): " + string.Join(", ", zero));
    }
    internal const ulong CzSeedBase = 20000;
}

public static partial class FuzzTests
{
    /// <summary>0.3.32: the digest the reports quote, as a command. One line per seed 0-999, `seed events sha256(LogToJson)`, then
    /// the total events and the sha256 of those lines (each ending in \n). With a path, the lines are written there too. With
    /// hideNewOffers, the activations 0.3.32 offers only with a mana plan are not offered (the switch that shows the old digest).</summary>
    /// <summary>0.3.33: leave the multi-type cards out of the 1000 games (the digest proof). Test-only; false in the suite.</summary>
    internal static bool TestExcludeMultiType;
    internal static bool TestExcludeBatch1, TestExcludeBatch2, TestExcludeBatch3, TestExcludeBatch4;
    /// <summary>0.3.42: card batch 4's fuzz cards (one of each real card's test definition), split by seat parity.</summary>
    internal static readonly string[] Batch4EvenIds = { "b4_worship", "b4_torbran", "b4_opaleye", "b4_annex", "b4_prison", "b4_law", "b4_silence", "b4_tower" };
    internal static readonly string[] Batch4OddIds = { "b4_genji", "b4_thorin", "b4_norika", "b4_eiganjo", "b4_desert", "b4_goldspan", "b4_blade", "b4_hook" };
    internal const string ShapePrefix = "s_";
    internal const int ShapeGroupSize = 9;
    internal static bool TestExcludeShapes;
    /// <summary>0.3.55: the shape files whose cards are in the 1000 games. A new engine slice adds its own prefix here.</summary>
    internal static readonly string[] ShapeFilePrefixes = { "b5-", "b6a-", "b6a2-", "b6a3-", "b6a4-", "b6b-", "b7b-", "e7a-", "e8a-", "e8b-", "e9a-", "e9b-", "e10-", "ward-", "modes-", "x-", "convoke-", "aura-", "exile-", "castfree-", "ways-", "mix-", "payx-", "banner-", "copytoken-", "combat-", "types-", "walker-", "class-", "rift-", "hidden-", "monarch-", "sneak-", "stackcopy-", "attackduty-", "described-", "composed-", "group-", "choose-", "saga-", "prepare-" };
    /// <summary>E10: a new slice's cards are groups of their own, in seed % 8 == 1, so the older cards keep their groups and games.</summary>
    private static readonly string[] LaterGroups = { ShapePrefix + "e10-" };
    /// <summary>Ward (D94): the shape files "ward-" are only in these decks, so the older groups and E10's keep their cards.</summary>
    private const string WardShapes = ShapePrefix + "ward-";
    private static readonly string[] WardDeck = new[] { (WardShapes + "esper-sentinel", 4), ("fz_warded", 4), ("fz_shot", 6), ("plateau", 10) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    /// <summary>Modes (D95): the shape files "modes-" are only in these decks (seed % 8 == 3), with creatures, targets for each mode and mana.</summary>
    private const string ModesShapes = ShapePrefix + "modes-";
    /// <summary>{X} costs (D96): the shape files "x-" are only in these decks (seed % 8 == 0), with creatures, targets and mana for a large X.</summary>
    /// <summary>Convoke (D97): the shape files "convoke-" are only in these games (seed % 16 == 15; 7 holds the only paused activation), where every player has the Rescuer as commander, so Path makes {W} and scries.</summary>
    private const string ConvokeShapes = ShapePrefix + "convoke-";
    private static readonly string[] ConvokeDeck = new[] { (ConvokeShapes + "obelisk-of-urd", 5), (ConvokeShapes + "path-of-ancestry", 6), ("fz_warded", 6), ("fz_shot", 2), ("plateau", 6) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool ConvokeGame(ulong seed, int? players) => seed % 16 == 15 && !TestExcludeShapes && players == null;
    /// <summary>Auras (D98): the shape files "aura-" are only in these games (seed % 16 == 13), with creatures, basic lands, Banishing Light and removal for it.</summary>
    private const string AuraShapes = ShapePrefix + "aura-";
    private static readonly string[] AuraDeck = new[] { (AuraShapes + "ethereal-armor", 4), (AuraShapes + "all-that-glitters", 4), (AuraShapes + "ossification", 4), (ShapePrefix + "b6a3-banishing", 5), (ModesShapes + "return-to-nature", 4), ("fz_warded", 5), ("fz_shot", 2), ("plains", 12), ("forest", 5) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    /// <summary>Play from exile (D99): the shape files "exile-" are only in these games (seed % 16 == 5; Commander's 40 life, so Dragonhawk is cast), with Mountains and cheap creatures of power 4 for it to count.</summary>
    private const string ExileShapes = ShapePrefix + "exile-";
    private static readonly string[] ExileDeck = new[] { (ExileShapes + "cori-mountain-monastery", 6), (ExileShapes + "outpost-siege", 6), (ExileShapes + "dragonhawk", 6), ("fz_strong", 8), ("mountain", 16) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool ExileGame(ulong seed) => seed % 16 == 5 && !TestExcludeShapes;
    private static bool AuraGame(ulong seed) => seed % 16 == 13 && !TestExcludeShapes;
    /// <summary>0.3.65: an Aura game begins with the first player's Aura already exiled by the second player's Banishing Light, and a Return to Nature with the Forests
    /// for it ready for the first player: "asked as it comes back" (303.4f) is then reached often, not by luck. Draws from no random stream. Returns the log's length.</summary>
    private static int SetUpExiledAura(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        int Card(int p, string id) => eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id);
        void Put(int p, string id, Zone to) => eng.TestMoveObject(Card(p, id), to);
        int On(string id) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id);
        Put(0, "fz_warded", Zone.Battlefield);
        Put(0, AuraShapes + "ethereal-armor", Zone.Battlefield);
        if (eng.Pending is EntryChoiceRequest q) eng.SubmitDecision(new EntryChoiceResponse(q.RequestId, q.PlayerIndex, q.Options[0]));
        int aura = On(AuraShapes + "ethereal-armor");
        Put(1, ShapePrefix + "b6a3-banishing", Zone.Battlefield);
        for (int i = 0; i < 40 && !(eng.Pending is PriorityActionRequest && eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty); i++)
            if (eng.Pending is AbilityTargetsRequest t) eng.SubmitDecision(new AbilityTargetsResponse(t.RequestId, t.PlayerIndex, ImmutableArray.Create(new Target(TargetType.Permanent, aura))));
            else if (eng.Pending is PriorityActionRequest pr) eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
            else TestHelpers.AutoHandleNonPriority(eng);
        if (eng.State.Battlefield.Contains(aura)) throw new Exception("Aura game setup: the Aura isn't exiled");
        Put(0, "forest", Zone.Battlefield); Put(0, "forest", Zone.Battlefield); Put(0, ModesShapes + "return-to-nature", Zone.Hand);
        return eng.Log.Count;
    }
    /// <summary>D99: half of the play-from-exile games begin with the first player's Strong Ogre and Dragonhawk in play and two cards exiled by it, the other half (Dragonhawk
    /// ends games early) with an Outpost Siege of each word, so all of it is reached often, not by luck. Draws from no random stream. Returns the log's length.</summary>
    private static int SetUpExile(GameEngine eng, bool dragonhawk)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (var (p, id, word) in dragonhawk ? new[] { (0, "fz_strong", ""), (0, ExileShapes + "dragonhawk", "") } : new[] { (0, ExileShapes + "outpost-siege", "Khans"), (1, ExileShapes + "outpost-siege", "Dragons") })
        {
            eng.TestMoveObject(eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id), Zone.Battlefield);
            for (int i = 0; i < 40 && !(eng.Pending is PriorityActionRequest && eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty); i++)
                if (eng.Pending is PriorityActionRequest pr) eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                else if (eng.Pending is EntryChoiceRequest q) eng.SubmitDecision(new EntryChoiceResponse(q.RequestId, q.PlayerIndex, word));
                else TestHelpers.AutoHandleNonPriority(eng);
        }
        if (dragonhawk ? eng.State.PlayPermissions?.Count != 2 : eng.State.Battlefield.Count(x => eng.State.Objects[x].ChosenWord != null) != 2) throw new Exception("play-from-exile game setup");
        return eng.Log.Count;
    }
    /// <summary>Casting while something resolves (D100): the shape files "castfree-" are only in these games (seed % 16 == 11, beside the modes cards), 40 life. The first two
    /// players begin with an ogre of power 4, a Buster Sword, six lands, a Rishkar's Expertise and a Big Score. Draws from no random stream. Returns the log's length.</summary>
    private const string FreeCastShapes = ShapePrefix + "castfree-";
    private static readonly string[] FreeCastDeck = new[] { (FreeCastShapes + "rishkars-expertise", 5), (FreeCastShapes + "buster-sword", 5), (ShapePrefix + "b6a2-big-score", 5), ("fz_strong", 6), ("forest", 10), ("plateau", 10) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool FreeCastGame(ulong seed) => seed % 16 == 11 && !TestExcludeShapes;
    private static int SetUpFreeCast(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
            foreach (var (id, to) in new[] { ("fz_strong", Zone.Battlefield), (FreeCastShapes + "buster-sword", Zone.Battlefield), (FreeCastShapes + "rishkars-expertise", Zone.Hand), (ShapePrefix + "b6a2-big-score", Zone.Hand) }.Concat(Enumerable.Repeat(("forest", Zone.Battlefield), 6)))
                eng.TestMoveObject(eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id), to);
        return eng.Log.Count;
    }
    /// <summary>The ways to pay (D101): the shape files "ways-" are only in these games (seed % 16 == 3, beside the modes cards), 40 life, with white creatures to tap and Samurai to cast.
    /// Draws from no random stream.</summary>
    private const string WaysShapes = ShapePrefix + "ways-";
    private static readonly string[] WaysDeck = new[] { (WaysShapes + "winds-of-abandon", 5), (WaysShapes + "kentaro", 5), (WaysShapes + "prismatic-strands", 5), ("fz_strong", 4), ("plains", 14), ("mountain", 4) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool WaysGame(ulong seed) => seed % 16 == 3 && !TestExcludeShapes;
    /// <summary>Mana in any combination of colours (D102): the shape files "mix-" are only in these games (seed % 16 == 8, beside the {X} cards), 40 life. The first two players
    /// begin with a Klauth, a Crucible with four storage counters, a Dragon with an ability and three lands. Draws from no random stream. Returns the log's length.</summary>
    private const string MixShapes = ShapePrefix + "mix-";
    private static readonly string[] MixDeck = new[] { (MixShapes + "klauth", 3), (MixShapes + "crucible-of-the-spirit-dragon", 4), ("fz_drake", 6), ("fz_strong", 4), ("mountain", 8), ("forest", 6) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool MixGame(ulong seed) => seed % 16 == 8 && !TestExcludeShapes;
    private static int SetUpMix(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
        {
            foreach (string id in new[] { MixShapes + "klauth", MixShapes + "crucible-of-the-spirit-dragon", "fz_drake", "mountain", "mountain", "forest" })
                eng.TestMoveObject(eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id), Zone.Battlefield);
            eng.TestSetCounters(eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == MixShapes + "crucible-of-the-spirit-dragon" && eng.State.Objects[x].ControllerIndex == p), 4, "storage");
        }
        return eng.Log.Count;
    }
    /// <summary>Depala and the Banners (D103): the shape files "payx-" and "banner-" are only in these games (seed % 16 == 0, beside the {X} cards), 40 life. The first two players
    /// begin with a Depala, a Konda's Banner, a Dwarf and seven lands, and a Banner of Kinship in hand. Draws from no random stream. Returns the log's length.</summary>
    private const string PayXShapes = ShapePrefix + "payx-", BannerShapes = ShapePrefix + "banner-";
    private static readonly string[] BannerDeck = new[] { (PayXShapes + "depala", 4), (BannerShapes + "kondas-banner", 4), (BannerShapes + "of-kinship", 4), ("fz_dwarf", 10), ("plateau", 12), ("e10_vein", 6) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool BannerGame(ulong seed) => seed % 16 == 0 && !TestExcludeShapes;
    private static int SetUpBanner(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
            foreach (var (id, to) in new[] { (PayXShapes + "depala", Zone.Battlefield), (BannerShapes + "kondas-banner", Zone.Battlefield), ("fz_dwarf", Zone.Battlefield), (BannerShapes + "of-kinship", Zone.Hand), ("e10_vein", Zone.Battlefield) }.Concat(Enumerable.Repeat(("plateau", Zone.Battlefield), 6)))
                eng.TestMoveObject(eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id), to);
        return eng.Log.Count;
    }
    /// <summary>Token copies (D104): the shape files "copytoken-" are only in these games (seed % 16 == 7), 40 life. The first two players begin with Helm of the Host on a Dwarf, Cadric and
    /// seven lands, and a legendary creature in hand. Draws from no random stream. Returns the log's length.</summary>
    private const string CopyTokenShapes = ShapePrefix + "copytoken-";
    private static readonly string[] CopyTokenDeck = new[] { (CopyTokenShapes + "helm-of-the-host", 3), (CopyTokenShapes + "cadric", 3), ("fz_dwarf", 8), ("e9a_regent", 6), ("e9a_blade", 6), ("plateau", 12), ("e10_vein", 6) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool CopyTokenGame(ulong seed) => seed % 16 == 7 && seed != 135 && !TestExcludeShapes; // not 135: the only game that reaches activationPaused, and these cards would reshuffle it
    private static int SetUpCopyToken(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
        {
            foreach (var (id, to) in new[] { (CopyTokenShapes + "helm-of-the-host", Zone.Battlefield), ("fz_dwarf", Zone.Battlefield), (CopyTokenShapes + "cadric", Zone.Battlefield), ("e9a_regent", Zone.Hand), ("e10_vein", Zone.Battlefield) }.Concat(Enumerable.Repeat(("plateau", Zone.Battlefield), 6)))
                eng.TestMoveObject(eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id), to);
            int On(string id) => eng.State.Battlefield.First(x => eng.State.Objects[x].DefinitionId == id && eng.State.Objects[x].ControllerIndex == p);
            eng.TestFact(new AttachedEvent(0, On(CopyTokenShapes + "helm-of-the-host"), null, new Target(TargetType.Permanent, On("fz_dwarf")), "setup", null));
        }
        return eng.Log.Count;
    }
    /// <summary>Changeling, riot, "can't be countered" and Sensei Golden-Tail (D106): the shape files "types-" are only in these games (seed % 16 == 2, beside the ward cards), 40 life. The first two players begin with
    /// Rhythm of the Wild, Taurean Mauler, Sensei and lands. Draws from no random stream. Returns the log's length.</summary>
    private const string TypesShapes = ShapePrefix + "types-";
    private static readonly string[] TypesDeck = new[] { (TypesShapes + "taurean-mauler", 5), (TypesShapes + "rhythm-of-the-wild", 3), (TypesShapes + "sensei-golden-tail", 3), ("grizzly", 4), ("cancel", 3), ("plateau", 10), ("forest", 4), ("island", 4) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool TypesGame(ulong seed) => seed % 16 == 2 && !TestExcludeShapes;
    private static int SetUpTypes(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
            foreach (var id in new[] { TypesShapes + "taurean-mauler", TypesShapes + "sensei-golden-tail", TypesShapes + "rhythm-of-the-wild", "forest", "island", "island" }.Concat(Enumerable.Repeat("plateau", 3)))
                eng.TestMoveObject(eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id), Zone.Battlefield);
        return eng.Log.Count;
    }
    /// <summary>Goad, "isn't blocked" and the Axe (D105): the shape files "combat-" are only in these games (seed % 16 == 10, beside the ward cards), 40 life. The first two players begin with
    /// Glóin, Dwarven Vigilantes, Dáin and lands. Draws from no random stream. Returns the log's length.</summary>
    private const string CombatShapes = ShapePrefix + "combat-";
    private static readonly string[] CombatDeck = new[] { (CombatShapes + "dain-ironfoot", 3), (CombatShapes + "dwarven-vigilantes", 5), (CombatShapes + "gloin-dwarf-emissary", 3), ("e10_vein", 8), ("plateau", 14) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool CombatGame(ulong seed) => seed % 16 == 10 && seed % 64 is not (58 or 26 or 42) && !TestExcludeShapes;
    private static int SetUpCombat(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
            foreach (var id in new[] { CombatShapes + "gloin-dwarf-emissary", CombatShapes + "dwarven-vigilantes", CombatShapes + "dain-ironfoot" }.Concat(Enumerable.Repeat("plateau", 4)))
                eng.TestMoveObject(eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id), Zone.Battlefield);
        return eng.Log.Count;
    }
    /// <summary>Classes, ignored dice and Underdark Rift (D109): the shape files "class-" and "rift-" are only in these games (seed % 64 == 58, every fourth of the goad games, which keep the rest), 40 life. The first two
    /// players begin with Barbarian Class, the Rift, two creatures and lands. Draws from no random stream. Returns the log's length.</summary>
    private const string ClassShapes = ShapePrefix + "class-", RiftShapes = ShapePrefix + "rift-";
    private static readonly string[] ClassDeck = new[] { (ClassShapes + "barbarian", 4), (RiftShapes + "underdark-rift", 8), ("grizzly", 8), ("plateau", 14), ("forest", 4) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool ClassGame(ulong seed) => seed % 64 == 58 && !TestExcludeShapes;
    private static int SetUpClass(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
            foreach (var id in new[] { ClassShapes + "barbarian", RiftShapes + "underdark-rift", "grizzly", "grizzly" }.Concat(Enumerable.Repeat("plateau", 5)))
                eng.TestMoveObject(eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id), Zone.Battlefield);
        return eng.Log.Count;
    }
    /// <summary>Hidden cards (D110): the shape files "hidden-" are only in these games (seed % 64 == 26, every fourth of the goad games), 40 life. The first two players begin with Mystic Forge, Mosswort Bridge (which hides a card
    /// at once), two big creatures and lands. Draws from no random stream. Returns the log's length.</summary>
    private const string HiddenShapes = ShapePrefix + "hidden-";
    private static readonly string[] HiddenDeck = new[] { (HiddenShapes + "mystic-forge", 8), (HiddenShapes + "mosswort-bridge", 6), ("memoricide_dummy", 6), ("grizzly", 8), ("plateau", 6), ("forest", 12) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool HiddenGame(ulong seed) => seed % 64 == 26 && !TestExcludeShapes;
    private static int SetUpHidden(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
            foreach (var id in new[] { HiddenShapes + "mystic-forge", HiddenShapes + "mosswort-bridge", "memoricide_dummy", "memoricide_dummy" }.Concat(Enumerable.Repeat("forest", 5)))
                eng.TestMoveObject(eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id), Zone.Battlefield);
        return eng.Log.Count;
    }
    /// <summary>The monarch and Leonardo (D111 to D114): the shape files "monarch-" and "sneak-" are only in these games (seed % 64 == 42, every fourth of the goad games), 40 life. The first two players begin with Crown of Gondor, Leonardo,
    /// two creatures, two of the other player's cards (110.2a) and lands; with more than two players the second has 6 life, so what they control but don't own is exiled in some games. Draws from no random stream. Returns the log's length.</summary>
    private const string MonarchShapes = ShapePrefix + "monarch-", SneakShapes = ShapePrefix + "sneak-";
    private static readonly string[] MonarchDeck = new[] { (MonarchShapes + "crown-of-gondor", 4), (SneakShapes + "leonardo-sewer-samurai", 16), (WardShapes + "esper-sentinel", 8), ("grizzly", 8), ("plateau", 16) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool MonarchGame(ulong seed) => seed % 64 == 42 && !TestExcludeShapes;
    private static int SetUpMonarch(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        int Card(int p, string id) => eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id);
        foreach (int p in new[] { 0, 1 })
        {
            foreach (var id in new[] { MonarchShapes + "crown-of-gondor", SneakShapes + "leonardo-sewer-samurai", WardShapes + "esper-sentinel", "grizzly" }.Concat(Enumerable.Repeat("plateau", 7)))
                eng.TestMoveObject(Card(p, id), Zone.Battlefield);
            LeftBehindTests.Under(eng, Card(p, "grizzly"), 1 - p); LeftBehindTests.Under(eng, Card(p, "grizzly"), 1 - p);
        }
        if (eng.State.Players.Length > 2) eng.TestSetLife(1, 6); // so somebody goes while the game goes on
        return eng.Log.Count;
    }
    /// <summary>Copies on the stack (D116): the shape files "stackcopy-" are only in these games (seed % 64 == 20, beside the shape groups), 40 life. The first two players begin with Strionic Resonator, a creature of power 4, one with ward and lands, and with
    /// Wyll's Reversal, a trigger with a target and a spell with one in hand. Draws from no random stream. Returns the log's length.</summary>
    private const string StackCopyShapes = ShapePrefix + "stackcopy-";
    private static readonly string[] StackCopyDeck = new[] { (StackCopyShapes + "strionic-resonator", 4), (StackCopyShapes + "wylls-reversal", 10), ("fz_zapper", 10), ("fz_strong", 4), ("fz_warded", 4), ("fz_shot", 10), ("plateau", 18) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool StackCopyGame(ulong seed) => seed % 64 == 20 && !TestExcludeShapes;
    private static int SetUpStackCopy(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        void Put(int p, Zone to, params string[] ids)
        { foreach (var id in ids) eng.TestMoveObject(eng.State.Players[p].Library.First(x => eng.State.Objects[x].DefinitionId == id), to); }
        foreach (int p in new[] { 0, 1 })
        {
            Put(p, Zone.Battlefield, new[] { StackCopyShapes + "strionic-resonator", "fz_strong", "fz_warded" }.Concat(Enumerable.Repeat("plateau", 7)).ToArray());
            Put(p, Zone.Hand, StackCopyShapes + "wylls-reversal", "fz_zapper", "fz_shot");
        }
        return eng.Log.Count;
    }
    /// <summary>One effect on a described permanent (D127): the shape files "described-" are only in these games (seed % 64 == 62, beside the shape groups), 40 life. The first two players begin with those of the cards
    /// that have an ability to use, and with three of each basic land, and have five others in hand. Draws from no random stream. Returns the log's length.</summary>
    private const string DescribedShapes = ShapePrefix + "described-";
    private static readonly string[] Basics = { "plains", "island", "swamp", "mountain", "forest" };
    private static readonly string[] DescribedBegins = { "chronomaton", "herald-of-the-sun", "viridian-scout", "cathar-commando", "stonehorn-chanter", "air-marshal", "aether-spellbomb", "beacon-hawk", "infantry-veteran", "icy-manipulator", "horseshoe-crab",
        "arbor-elf", "dogged-hunter", "pegasus-courser", "midnight-guard" };
    private static string[] DescribedDeck => ShapeIds.Where(x => x.StartsWith(DescribedShapes, StringComparison.Ordinal)).SelectMany(x => Enumerable.Repeat(x, DescribedBegins.Contains(x[DescribedShapes.Length..]) ? 1 : 5)).Concat(Basics.SelectMany(x => Enumerable.Repeat(x, 7))).ToArray();
    private static bool DescribedGame(ulong seed) => seed % 64 == 62 && !TestExcludeShapes;
    private static int SetUpDescribed(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
            foreach (var id in DescribedBegins.Where((_, i) => i % 2 == p).Select(x => DescribedShapes + x).Concat(Basics).Concat(Basics).Concat(Basics))
                eng.TestMoveObject(eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id), Zone.Battlefield);
        foreach (int p in new[] { 0, 1 })
            foreach (string id in new[] { "acidic-slime", "righteousness", "assassinate", "elite-javelineer", "hyrax-tower-scout" }.Select(x => DescribedShapes + x)) // the rarest in hand
                if (!eng.State.Players[p].Hand.Any(x => eng.State.Objects[x].DefinitionId == id)) eng.TestMoveObject(eng.State.Players[p].Library.First(x => eng.State.Objects[x].DefinitionId == id), Zone.Hand);
        return eng.Log.Count;
    }
    /// <summary>Two or three effects that each work alone (D132): the shape files "composed-" are only in these games (seed % 64 == 54), 40 life. The first two players begin with the cards that have an ability to use and with lands,
    /// and have the spells in hand. Draws from no random stream. Returns the log's length.</summary>
    private const string ComposedShapes = ShapePrefix + "composed-";
    private static readonly string[] ComposedBegins = { "enslaved-dwarf", "looter", "darkwater-egg", "leonin-vanguard", "aethershield-artificer", "badgey", "surrak-and-goreclaw" };
    private static string[] ComposedDeck => ShapeIds.Where(x => x.StartsWith(ComposedShapes, StringComparison.Ordinal)).SelectMany(x => Enumerable.Repeat(x, 4)).Concat(Enumerable.Repeat(ComposedBlade, 2)).Concat(Basics.SelectMany(x => Enumerable.Repeat(x, 6))).ToArray();
    private const string ComposedBlade = ShapePrefix + "e8b-orcrist"; // used nowhere else in the 1,000 games: these seeds had its one use
    private static bool ComposedGame(ulong seed) => seed % 64 == 54 && !TestExcludeShapes;
    private static int SetUpComposed(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
        {
            int Find(string id) => eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id);
            foreach (var id in ComposedBegins.Select(x => ComposedShapes + x).Append(ComposedBlade).Concat(Basics).Concat(Basics).Concat(Basics)) eng.TestMoveObject(Find(id), Zone.Battlefield);
            foreach (var id in new[] { "appetite-for-the-unnatural", "magic-damper", "sovereigns-bite", "jayas-greeting", "absorb", "deadly-riposte", "makeshift-binding", "galadhrim-bow" }.Select(x => ComposedShapes + x))
                if (!eng.State.Players[p].Hand.Any(x => eng.State.Objects[x].DefinitionId == id)) eng.TestMoveObject(Find(id), Zone.Hand);
        }
        return eng.Log.Count;
    }
    /// <summary>Effects on a described group, proliferate and scry (D133): the shape files "group-" are only in these games (seed % 64 == 30), 40 life. The first two players begin with the cards that have an ability to use and with lands,
    /// and have the spells in hand. Draws from no random stream. Returns the log's length.</summary>
    private const string GroupShapes = ShapePrefix + "group-";
    private static readonly string[] GroupBegins = { "blood-age-general", "llanowar-druid", "crystal-ball", "leonin-bladetrap", "evolution-sage", "goblin-locksmith" };
    private const string GroupOri = ShapePrefix + "e9b-ori"; // used nowhere else in the 1,000 games: these seeds had its one use
    private static string[] GroupDeck => ShapeIds.Where(x => x.StartsWith(GroupShapes, StringComparison.Ordinal)).SelectMany(x => Enumerable.Repeat(x, 4)).Concat(Enumerable.Repeat(GroupOri, 2)).Concat(Basics.SelectMany(x => Enumerable.Repeat(x, 6))).ToArray();
    private static bool GroupGame(ulong seed) => seed % 64 == 30 && !TestExcludeShapes;
    private static int SetUpGroup(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
        {
            int Find(string id) => eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id);
            foreach (var id in GroupBegins.Select(x => GroupShapes + x).Append(GroupOri).Concat(Basics).Concat(Basics).Concat(Basics)) eng.TestMoveObject(Find(id), Zone.Battlefield);
            foreach (var id in new[] { "sunblast-angel", "virtues-ruin", "trumpet-blast", "basris-solidarity", "deluge", "contentious-plan", "cosmotronic-wave", "falter", "pyrophobia" }.Select(x => GroupShapes + x))
                if (!eng.State.Players[p].Hand.Any(x => eng.State.Objects[x].DefinitionId == id)) eng.TestMoveObject(Find(id), Zone.Hand);
        }
        return eng.Log.Count;
    }
    /// <summary>Modes that take what a spell takes (D134): the shape files "choose-" are only in these games (seed % 64 == 22), 40 life. The first two players begin with lands, two creatures to aim at,
    /// and each has half of the spells in hand. Draws from no random stream. Returns the log's length.</summary>
    private const string ChooseShapes = ShapePrefix + "choose-";
    private const string ChooseSpoils = ShapePrefix + "b6a2-seize-the-spoils"; // cast nowhere else in the 1,000 games: these seeds had it
    private static string[] ChooseDeck => ShapeIds.Where(x => x.StartsWith(ChooseShapes, StringComparison.Ordinal)).SelectMany(x => Enumerable.Repeat(x, 4)).Concat(Enumerable.Repeat(ChooseSpoils, 3)).Concat(Basics.SelectMany(x => Enumerable.Repeat(x, 6))).ToArray();
    private static bool ChooseGame(ulong seed) => seed % 64 == 22 && !TestExcludeShapes;
    private static int SetUpChoose(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
        {
            int Find(string id) => eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id);
            foreach (var id in new[] { ChooseShapes + "callous-inspector", ChooseShapes + "callous-inspector" }.Concat(Basics).Concat(Basics).Concat(Basics)) eng.TestMoveObject(Find(id), Zone.Battlefield);
            foreach (var id in ShapeIds.Where(x => x.StartsWith(ChooseShapes, StringComparison.Ordinal) && !x.EndsWith("callous-inspector", StringComparison.Ordinal)).Where((_, i) => i % 2 == p).Append(ChooseSpoils))
                if (!eng.State.Players[p].Hand.Any(x => eng.State.Objects[x].DefinitionId == id)) eng.TestMoveObject(Find(id), Zone.Hand);
        }
        return eng.Log.Count;
    }

    /// <summary>Chaos Dragon and "attacks each combat if able" (D117): the shape files "attackduty-" are only in these games (seed % 64 == 38, beside the shape groups), 40 life. The first two players begin with both creatures, lands and the
    /// made-up planeswalker Ro. Draws from no random stream. Returns the log's length.</summary>
    private const string AttackDutyShapes = ShapePrefix + "attackduty-";
    private static readonly string[] AttackDutyDeck = new[] { (AttackDutyShapes + "chaos-dragon", 6), (AttackDutyShapes + "headlong-ogre", 6), (WalkerShapes + "emberwise", 3), ("plateau", 12) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool AttackDutyGame(ulong seed) => seed % 64 == 38 && !TestExcludeShapes;
    private static int SetUpAttackDuty(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
            foreach (var id in new[] { AttackDutyShapes + "chaos-dragon", AttackDutyShapes + "headlong-ogre", WalkerShapes + "emberwise" }.Concat(Enumerable.Repeat("plateau", 5)))
                eng.TestMoveObject(eng.State.Players[p].Library.First(x => eng.State.Objects[x].DefinitionId == id), Zone.Battlefield);
        return eng.Log.Count;
    }

    /// <summary>Sagas (D118): Summon: Yojimbo is only in these games (seed % 64 == 14, beside the shape groups), 40 life. The first two players begin with it (chapter I on the stack), creatures that attack into the price of
    /// chapters II and III, lands to pay it, and artifacts that chapter I can exile instead of the other Saga.</summary>
    private const string SagaShapes = ShapePrefix + "saga-";
    private static readonly string[] SagaDeck = new[] { (SagaShapes + "summon-yojimbo", 6), ("grizzly", 8), ("t_sword", 5), ("plateau", 16) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool SagaGame(ulong seed) => seed % 64 == 14 && !TestExcludeShapes;
    private static int SetUpSaga(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
            foreach (var id in new[] { "grizzly", "grizzly", "grizzly", "t_sword", "t_sword", "t_sword", SagaShapes + "summon-yojimbo" }.Concat(Enumerable.Repeat("plateau", 8)))
                eng.TestMoveObject(eng.State.Players[p].Library.First(x => eng.State.Objects[x].DefinitionId == id), Zone.Battlefield);
        return eng.Log.Count;
    }

    /// <summary>Prepared (D119): Lorehold Archivist is only in these games (seed % 64 == 46, beside the shape groups), 40 life. The first two players begin with it, creature and artifact cards in the graveyard, lands to cast
    /// its spell, and there is damage that kills it while its spell waits.</summary>
    private const string PrepareShapes = ShapePrefix + "prepare-";
    private static readonly string[] PrepareDeck = new[] { (PrepareShapes + "lorehold-archivist", 6), ("grizzly", 8), ("t_sword", 5), ("fz_shot", 5), ("plateau", 18) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool PrepareGame(ulong seed) => seed % 64 == 46 && !TestExcludeShapes;
    private static int SetUpPrepare(GameEngine eng)
    {
        TestHelpers.KeepAllMulligans(eng);
        void Put(int p, Zone to, IEnumerable<string> ids)
        { foreach (var id in ids) eng.TestMoveObject(eng.State.Players[p].Library.First(x => eng.State.Objects[x].DefinitionId == id), to); }
        foreach (int p in new[] { 0, 1 })
        {
            Put(p, Zone.Battlefield, new[] { PrepareShapes + "lorehold-archivist" }.Concat(Enumerable.Repeat("plateau", 6)));
            Put(p, Zone.Graveyard, new[] { "grizzly", "grizzly", "grizzly", "t_sword", "t_sword" });
        }
        return eng.Log.Count;
    }
    /// <summary>Planeswalkers (D107): the shape files "walker-" are only in these games (seed % 32 == 12, beside the shape groups; with 28 too, Imperial Subduer never triggered in the 1,000 games), 40 life. The first two players begin with the made-up Ro, the
    /// Emberwise, two creatures and lands. Draws from no random stream. Returns the log's length.</summary>
    private const string WalkerShapes = ShapePrefix + "walker-";
    private static readonly string[] WalkerDeck = new[] { (WalkerShapes + "emberwise", 6), ("grizzly", 6), ("plateau", 12) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static bool WalkerGame(ulong seed) => seed % 32 == 12 && !TestExcludeShapes;
    /// <summary>D108: every other of these games (seed % 64 == 44) has the four cards of the second slice instead; the first two players begin with The Eternal Wanderer.</summary>
    private static readonly string[] WalkerCards = new[] { (WalkerShapes + "eternal-wanderer", 4), (WalkerShapes + "wandering-emperor", 4), (WalkerShapes + "banishing-slash", 4), (WalkerShapes + "druid-of-purification", 8), ("grizzly", 6), ("plateau", 9), ("forest", 7) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static int SetUpWalkers(GameEngine eng, bool cards)
    {
        TestHelpers.KeepAllMulligans(eng);
        foreach (int p in new[] { 0, 1 })
            foreach (var id in new[] { WalkerShapes + (cards ? "eternal-wanderer" : "emberwise"), "grizzly", "grizzly" }.Concat(Enumerable.Repeat("plateau", 3)).Concat(Enumerable.Repeat("forest", cards ? 2 : 0)))
                eng.TestMoveObject(eng.State.Players[p].Library.Concat(eng.State.Players[p].Hand).First(x => eng.State.Objects[x].DefinitionId == id), Zone.Battlefield);
        return eng.Log.Count;
    }
    private const string XShapes = ShapePrefix + "x-";
    private static readonly string[] XDeck = new[] { (XShapes + "magmaquake", 4), (XShapes + "tyvars-stand", 4), (XShapes + "klauths-will", 4), (XShapes + "green-suns-twilight", 4), ("mountain", 9), ("forest", 11) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static readonly string[] ModesDeck = new[] { (ModesShapes + "return-to-nature", 4), (ModesShapes + "umezawas-jitte", 4), (ModesShapes + "tarrasque", 3), (ModesShapes + "dawns-truce", 4), ("plateau", 6), ("forest", 8) }.SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();
    private static List<CardDefinition>? _shapes;
    internal static int Shard(ulong a, ulong b)
    {
        var reach = new Reach(); int bad = 0;
        ulong? only16 = Environment.GetEnvironmentVariable("ONLY16") is { } o16 ? ulong.Parse(o16) : null; // one slice's games: seed % 16 (auras 13, play from exile 5)
        for (ulong s = a; s < b; s++)
            if (only16 is { } r16 ? s % 16 == r16 : Environment.GetEnvironmentVariable("ONLY46") == null || s % 8 is 1 or 2 or 4 or 6)
                try { RunOneManaAwareSeed(s, reach); }
                catch (Exception e) { bad++; Console.WriteLine($"BAD seed {s}: {(e.InnerException ?? e).GetType().Name} {e.Message} @ {string.Join(" < ", (e.StackTrace ?? "").Split('\n').Take(4).Select(x => x.Trim().Split(" in ")[0]))}"); }
        Console.WriteLine(reach);
        Console.WriteLine("SH " + string.Join(" ", ShapePool().Select(d => $"{d.Id}={reach.ShapesPlayed.GetValueOrDefault(d.Id)}/{reach.ShapesCast.GetValueOrDefault(d.Id)}/{reach.ShapesUsed.GetValueOrDefault(d.Id)}/{(HasUse(d) ? 1 : 0)}/{reach.ShapesFree.GetValueOrDefault(d.Id)}")));
        Console.WriteLine($"DONE {a}-{b} bad={bad}"); return bad > 0 ? 1 : 0;
    }
    /// <summary>One card per shape file, under the id s_[file name], so no example card with the same id leaves the pool.</summary>
    internal static List<CardDefinition> ShapePool() => _shapes ??= System.IO.Directory.GetFiles(System.IO.Path.Combine(HardeningTests.FindRepoRoot()!, "src", "MtgEngine.Tests", "data", "shapes"), "*.json")
        .Where(f => ShapeFilePrefixes.Any(x => System.IO.Path.GetFileName(f).StartsWith(x, StringComparison.Ordinal))).OrderBy(f => System.IO.Path.GetFileName(f), StringComparer.Ordinal)
        .Select(f =>
        {
            var d = LoadShape(f).First();
            return d.Supported ? d : throw new Exception($"shape {d.Id}: {d.UnsupportedReason}");
        }).ToList();
    private static IEnumerable<CardDefinition> LoadShape(string file)
    {
        var n = System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(file))!;
        n["cards"]![0]!["id"] = ShapePrefix + System.IO.Path.GetFileNameWithoutExtension(file);
        return DslLoader.LoadFromJson(n.ToJsonString()).All;
    }
    /// <summary>D105: the tokens the "combat-" cards make, and D119: the prepare spells of the "prepare-" cards. The older shape files' own tokens (a createToken with its own definition) are still not in the pool, so those cards make nothing in these games
    /// (found in 0.3.71; adding them changes the older games, so it wants its own look at the reach floors).</summary>
    private static IEnumerable<CardDefinition> OwnDefinitions() => System.IO.Directory.GetFiles(System.IO.Path.Combine(HardeningTests.FindRepoRoot()!, "src", "MtgEngine.Tests", "data", "shapes"), "*.json").Where(f => System.IO.Path.GetFileName(f) is var n && (n.StartsWith("combat-", StringComparison.Ordinal) || n.StartsWith("choose-", StringComparison.Ordinal) || n.StartsWith("prepare-", StringComparison.Ordinal))).OrderBy(f => f, StringComparer.Ordinal).SelectMany(f => LoadShape(f).Skip(1));
    /// <summary>E10: a seeded answer to "choose a color / a creature type": three times in four the commonest type of the player's own creature
    /// cards (a random one of all types is nearly never theirs, so "the chosen type" did nothing), otherwise any word offered.</summary>
    private static string SeededWord(GameEngine eng, int player, ImmutableArray<string> options, Random rng)
    {
        var p = eng.State.Players[player];
        var own = p.Library.Concat(p.Hand).Concat(eng.State.Battlefield.Where(x => eng.State.Objects[x].ControllerIndex == player))
            .Select(x => eng.Cards.Get(eng.State.Objects[x].DefinitionId)).Where(d => d.Types?.Contains("Creature") == true).SelectMany(d => d.Subtypes ?? Enumerable.Empty<string>())
            .Where(options.Contains).ToList();
        return own.Count > 0 && rng.Next(4) > 0 ? own.GroupBy(x => x).OrderByDescending(x => x.Count()).ThenBy(x => x.Key, StringComparer.Ordinal).First().Key : options[rng.Next(options.Length)];
    }
    /// <summary>A card with something to use: a spell effect, a trigger or an activated ability that isn't a mana ability.</summary>
    private static bool HasUse(CardDefinition d) => d.Types!.Any(t => t is "Instant" or "Sorcery") || d.Triggers is { Count: > 0 } || (d.Activated ?? Enumerable.Empty<ActivatedDef>()).Any(a => !a.IsManaAbility);
    private static void CountShapeUse(GameEngine eng, Reach reach, int played = 0)
    {
        static void Add(Dictionary<string, int> to, string id) { if (id.StartsWith(ShapePrefix, StringComparison.Ordinal)) to[id] = to.GetValueOrDefault(id) + 1; }
        var spells = new Dictionary<int, string>(); // a spell's stack id -> its card
        var names = new Dictionary<int, string>(); // a permanent's object id -> its card
        var playable = new HashSet<int>(); var hawk = new HashSet<int>(); // D99
        var hidden = new HashSet<int>(); var forges = new HashSet<int>(); // D110: the cards under them, the Forge's abilities
        var goadedEver = new HashSet<int>(); // D117
        var axes = new HashSet<int>(); // D105: Dáin's triggers on the stack
        var walkers = new HashSet<int>(); var owners = new HashSet<int>(); var damagedLast = new HashSet<int>(); // D107: planeswalkers seen, and those whose last loss was damage
        bool freeCast = false, freeCost = false; // D100: a free cast is being made; its additional cost was paid
        bool helped = false;
        int playedFrom = played > 0 ? eng.Log[played - 1].Seq : -1;
        var waiting = new HashSet<int>(); // D119: the permanents that are prepared
        var taxes = new Dictionary<int, int>(); // D118: each player's attack prices from chapters
        bool added = false; // the roll of this resolution had a number added to it
        foreach (var e in eng.Log)
        {
            if (e is DecisionLoggedEvent { Response: ManaSourcesResponse { Convoke: { IsDefaultOrEmpty: false } } }) helped = true; // D97
            else if (e is DecisionLoggedEvent { Request: ManaPaymentRequest left, Response: ManaPaymentResponse } && helped) { helped = false; reach.ConvokeCasts++; if (!left.Cost.IsZero) reach.ConvokeMixed++; }
            else if (e is TriggerPlacedEvent { DefinitionId: ConvokeShapes + "path-of-ancestry" }) reach.PathScries++;
            if (e is PlayPermissionGrantedEvent { Play: true } given) playable.Add(given.ObjectId); // D99
            if (e is ExileLinkCreatedEvent { FaceDown: true } hid) { reach.CardsHidden++; hidden.UnionWith(hid.ExiledIds); } // D110
            else if (e is ObjectMovedZoneEvent { FromZone: Zone.Library, NewObject.Zone: Zone.Stack }) reach.TopCast++;
            if (e is PreparedEvent pe) { reach.BecamePrepared++; waiting.Add(pe.ObjectId); } // D119
            else if (e is UnpreparedEvent ue) { reach.PreparedCast++; waiting.Remove(ue.ObjectId); }
            else if (e is ObjectMovedZoneEvent { FromZone: Zone.Battlefield } wentAway && waiting.Remove(wentAway.OldObjectId)) reach.PreparedUnused++;
            else if (e is TokenCreatedEvent { Reason: "Restore Relic creates a token copy" }) reach.RelicTokens++;
            if (e is TargetsChangedEvent) reach.TargetsChanged++; // D116
            else if (e is AttackBarredEvent) reach.AttackersBarred++; // D117
            else if (e is TriggerQueuedEvent { Trigger.Chapter: > 0 and var ch }) { if (ch == 1) reach.ChapterOne++; else if (ch == 2) reach.ChapterTwo++; else if (ch == 3) reach.ChapterThree++; else reach.ChapterFour++; } // D118
            else if (e is ObjectMovedZoneEvent { FromZone: Zone.Battlefield } gone && gone.Reason.Contains("704.5s", StringComparison.Ordinal)) reach.SagasSacrificed++;
            else if (e is AttackTaxedEvent tax) taxes[tax.Player] = tax.UntilTurnOf;
            else if (e is TurnStartedEvent began) foreach (int p in taxes.Where(t => t.Value == began.ActivePlayer).Select(t => t.Key).ToList()) taxes.Remove(p);
            if (e is AttackersDeclaredEvent went && went.Assignments.Any(a => a.PlaneswalkerId == null && taxes.ContainsKey(a.DefenderPlayerIndex))) reach.TaxedAttacks++;
            else if (e is PermanentGoadedEvent g1) goadedEver.Add(g1.ObjectId);
            else if (e is DecisionLoggedEvent { Request: DeclareAttackersRequest own } && own.LegalAttackers.Any(a => a.MustAttack != null && !goadedEver.Contains(a.CreatureId))) reach.OwnMustAttack++;
            else if (e is DiceRolledEvent) added = e is DiceRolledEvent { Added: not null };
            else if (e is SpellResolvedEvent) added = false;
            else if (e is AbilityCopiedEvent { Item.Kind: StackItemKind.TriggeredAbility } && !added) reach.TriggersCopied++;
            else if (e is SpellCopiedEvent && added) reach.RolledCopies++;
            if (e is MonarchEvent me) { if (me.Reason == "726.2") reach.MonarchMoved++; else reach.MonarchMade++; } // D112
            else if (e is TriggerPlacedEvent { DefinitionId: Monarch.DefId } mt && mt.TriggerName.Contains("end step", StringComparison.OrdinalIgnoreCase)) reach.MonarchDrew++;
            else if (e is ReplacementAppliedEvent fr && ReplacementEngine.DecodeSelfEntryId(fr.ReplacementId) is { AbilityIndex: ReplacementEngine.FinalityIndex }) reach.FinalityExiled++; // D113
            else if (e is SpellCastEvent sc3 && (sc3.Choices?.EntersWith != null || sc3.Choices?.Way == Ways.Sneak)) { if (sc3.Choices.EntersWith != null) reach.SmallFromGraveyard++; if (sc3.Choices.Way == Ways.Sneak) reach.SneakPaid++; } // D114
            else if (e is AttackerAddedEvent aa && names.GetValueOrDefault(aa.AttackerId) == SneakShapes + "leonardo-sewer-samurai") reach.SneakedIn++;
            else if (e is ObjectMovedZoneEvent { Reason: "800.4a: its controller left the game" }) reach.LeftBehindExiled++; // D111
            if (e is ObjectMovedZoneEvent { Reason: "exiled from the top of the library", CauseStackId: int fs } && forges.Contains(fs)) reach.TopExiled++;
            else if (e is AbilityActivatedEvent { Item.DefinitionId: HiddenShapes + "mystic-forge" } fa) forges.Add(fa.Item.StackId);
            else if (e is ObjectMovedZoneEvent { FromZone: Zone.Exile } from && hidden.Contains(from.OldObjectId)) { if (from.NewObject.Zone == Zone.Stack) reach.HiddenCast++; else if (from.NewObject.Zone == Zone.Battlefield) reach.HiddenLand++; }
            else if (e is DecisionLoggedEvent { Request: FreeCastRequest, Response: FreeCastResponse fcp }) { freeCast = fcp.OptionIndex != null; freeCost = false; if (!freeCast) reach.FreeDeclined++; } // D100
            else if (freeCast && e is DecisionLoggedEvent { Response: CancelResponse }) { freeCast = false; reach.FreeTakenBack++; }
            else if (freeCast && e is ObjectMovedZoneEvent { Reason: "discarded (cost)" }) freeCost = true;
            else if (e is PlayPermissionEndedEvent ended && playable.Contains(ended.ObjectId)) reach.ExileEnded++;
            else if (e is ObjectMovedZoneEvent mz && playable.Contains(mz.OldObjectId)) { if (mz.NewObject.Zone == Zone.Stack) reach.ExileSpells++; else if (mz.NewObject.Zone == Zone.Battlefield) reach.ExileLands++; }
            else if (e is TriggerPlacedEvent { DefinitionId: ExileShapes + "outpost-siege" } sw) { if (sw.TriggerName.Contains("upkeep", StringComparison.OrdinalIgnoreCase)) reach.SiegeKhans++; else reach.SiegeDragons++; }
            else if (e is TriggerPlacedEvent { FromDelayed: true, DefinitionId: ExileShapes + "dragonhawk" } dh) hawk.Add(dh.StackId);
            else if (e is DamageDealtEvent { Amount: >= 4, CauseStackId: int by1 } && hawk.Contains(by1)) reach.HawkDamage++;
            if (e is DecisionLoggedEvent { Request: ChooseXRequest { SourceStackId: not null }, Response: ChooseXResponse px }) { if (px.X > 0) reach.XPaid++; else reach.XPaidZero++; } // D103
            else if (e is DecisionLoggedEvent { Request: OptionalEffectRequest oq, Response: OptionalEffectResponse { Use: false } } && oq.Description.Contains("{X}", StringComparison.Ordinal)) reach.XDeclined++;
            else if (e is AttachedEvent { NewHost: not null, Reason: "equip" } ka && names.GetValueOrDefault(ka.AttachmentId) == BannerShapes + "kondas-banner") reach.BannerMoved++;
            else if (e is ObjectMovedZoneEvent { NewObject: { Zone: Zone.Battlefield, DefinitionId: BannerShapes + "of-kinship", Counters: not null } }) reach.BannerCounted++;
            if (e is ReplacementAppliedEvent { Kind: Riot.Node }) reach.RiotCounters++; else if (e is ReplacementAppliedEvent { Kind: Riot.HasteKind }) reach.RiotHaste++; // D106
            else if (e is ContinuousCreatedEvent { Effect: { Node: "changeTypes", Origin: "resolution" } }) reach.Trained++;
            else if (e is TriggerPlacedEvent { DefinitionId: TypesShapes + "taurean-mauler" }) reach.MaulerTriggers++;
            else if (e is SpellResolvedEvent { Outcome: SpellOutcome.None } sr && eng.Log.OfType<SpellCastEvent>().Any(c => c.StackId == sr.StackId && c.DefinitionId == "cancel")) reach.KeptFromCounter++;
            if (e is ObjectMovedZoneEvent { FromZone: Zone.Stack, NewObject: { Zone: Zone.Battlefield, DefinitionId: WalkerShapes + "emberwise" } wn }) { reach.WalkersCast++; walkers.Add(wn.Id); } // D107
            else if (e is ObjectMovedZoneEvent { NewObject: { Zone: Zone.Battlefield, DefinitionId: WalkerShapes + "emberwise" } wm }) walkers.Add(wm.Id);
            else if (e is AbilityActivatedEvent { Loyalty: true } la) { int by3 = la.Item.AbilityIndex; if (by3 == 0) reach.LoyaltyUp++; else if (by3 == 1) reach.LoyaltyZero++; else reach.LoyaltyDown++; damagedLast.Remove(la.Item.SourceObjectId); }
            else if (e is AttackersDeclaredEvent ad) reach.WalkersAttacked += ad.Assignments.Count(a => a.PlaneswalkerId != null);
            else if (e is DamageDealtEvent { LoyaltyLost: not null, RecipientObjectId: int hit } hd) { if (hd.IsCombat) reach.WalkerCombatDamage++; else reach.WalkerOtherDamage++; damagedLast.Add(hit); }
            else if (e is ObjectMovedZoneEvent { FromZone: Zone.Battlefield, NewObject.Zone: Zone.Graveyard } wg && walkers.Contains(wg.OldObjectId) && wg.Reason.Contains("704.5i", StringComparison.Ordinal)) { if (damagedLast.Contains(wg.OldObjectId)) reach.WalkersGoneByDamage++; else reach.WalkersGoneByCost++; }
            if (e is ClassLevelChangedEvent cl) { if (cl.Level == 2) reach.ClassLevel2++; else reach.ClassLevel3++; } // D109
            else if (e is DiceRolledEvent { Ignored: not null }) reach.DiceIgnored++;
            else if (e is ObjectMovedZoneEvent { LibraryBeneath: not null }) reach.PutBeneath++;
            if (e is DecisionLoggedEvent { Request: ChooseObjectsRequest co, Response: ChooseObjectsResponse cs }) { if (co.ForPlayer != null) reach.KeptEach++; else if (co.Min == 0) { if (cs.Chosen.IsEmpty) reach.EachDeclined++; else reach.EachChose++; } } // D108
            else if (e is DecisionLoggedEvent { Request: AbilityTargetsRequest { Min: 0, Cancelable: true }, Response: AbilityTargetsResponse { Targets.IsEmpty: true } }) reach.NoTargets++;
            else if (e is DelayedTriggerFiredEvent df && owners.Contains(df.TriggerId)) reach.OwnersReturns++; else if (e is DelayedTriggerCreatedEvent { Delayed: { StepOf: not null } dc }) owners.Add(dc.TriggerId);
            if (e is PermanentGoadedEvent) reach.Goaded++; else if (e is CombatDamageWithheldEvent) reach.WithheldDamage++; // D105
            else if (e is DecisionLoggedEvent { Request: DeclareAttackersRequest { Suggested: not null }, Response: DeclareAttackersResponse }) reach.ForcedAttacks++;
            else if (e is DecisionLoggedEvent { Request: OptionalEffectRequest vq, Response: OptionalEffectResponse { Use: false } } && vq.Description.StartsWith("Dwarven Vigilantes", StringComparison.Ordinal)) reach.UnblockedDeclined++;
            else if (e is TriggerPlacedEvent { DefinitionId: CombatShapes + "dain-ironfoot" } dt) axes.Add(dt.StackId);
            else if (e is AttachedEvent { NewHost: not null, CauseStackId: int by2 } && axes.Contains(by2)) reach.AxesAttached++;
            else if (e is ContinuousCreatedEvent { Effect: { Keyword: "double_strike", Origin: "resolution" } st } && st.SourceDefId == CombatShapes + "dain-ironfoot") reach.EquippedStrikes++;
            if (e is TokenCreatedEvent { Reason: var made }) { if (made == "Helm of the Host creates a token copy") reach.HelmCopies++; else if (made == "Cadric, Soul Kindler creates a token copy") reach.CadricCopies++; } // D104
            else if (e is TriggerPlacedEvent { FromDelayed: true, DefinitionId: CopyTokenShapes + "cadric" }) reach.MadeSacrificed++;
            else if (e is DecisionLoggedEvent { Request: OptionalEffectRequest cq, Response: OptionalEffectResponse { Use: false } } && cq.Description.StartsWith("Cadric", StringComparison.Ordinal)) reach.CadricDeclined++;
            if (e is ObjectMovedZoneEvent { NewObject: { Zone: Zone.Battlefield, AttachedTo: not null } }) reach.AuraEntered++; // D98
            if (e is StateBasedActionsEvent { Actions: var sbas }) reach.Sba704_5m += sbas.Count(a => a.Rule == "704.5m");
            if (e is DecisionLoggedEvent { Request: EntryChoiceRequest { EntryKind: "enchant" } } && e.Seq > playedFrom) reach.AuraAsked++;
            if (e is ObjectMovedZoneEvent { NewObject.Zone: Zone.Battlefield } en) names[en.NewObject.Id] = en.NewObject.DefinitionId;
            switch (e)
            {
                case ObjectMovedZoneEvent { NewObject.Zone: Zone.Stack } m: Add(reach.ShapesCast, m.NewObject.DefinitionId); break;
                case SpellCastEvent c:
                    spells[c.StackId] = c.DefinitionId;
                    if (freeCast) { freeCast = false; reach.FreeMade++; if (freeCost) reach.FreeExtraCost++; } // D100
                    break;
                case SpellResolvedEvent { Outcome: not (SpellOutcome.Fizzle or SpellOutcome.EnterBattlefield) } r when spells.TryGetValue(r.StackId, out var id): Add(reach.ShapesUsed, id); break;
                case TriggerPlacedEvent t: Add(reach.ShapesUsed, t.DefinitionId); break;
                case AbilityActivatedEvent a: Add(reach.ShapesUsed, a.Item.DefinitionId); break;
                case DecisionLoggedEvent { Request: AlternativeCostRequest { SpellObjectId: null } q, Response: AlternativeCostResponse r } when q.Options[r.OptionIndex] is { Kind: "free", PermittedBy: int by } // E9a: the first equip for {0}
                    && names.TryGetValue(by, out var giver): Add(reach.ShapesFree, giver); break;
            }
        }
    }
    /// <summary>E10: older cards that were played but never used their ability until their decks got what they need.</summary>
    private static readonly HashSet<string> UsedSinceE10 = new(StringComparer.Ordinal) { ShapePrefix + "b5-dragonborn", ShapePrefix + "b5-takeno", ShapePrefix + "b6a-argentum",
        ShapePrefix + "b7b-chronicle-of-victory", ShapePrefix + "b7b-door-of-destinies", ShapePrefix + "b7b-vanquishers-banner", ShapePrefix + "e8a-koll-the-forgemaster" };
    /// <summary>Three decks for them (Balin and Savage Ventmaw in the third), after the other groups: many creatures of one type for "the chosen type", mana for {6} and equip {6}.</summary>
    private static readonly string[][] UsedGroups =
    {
        new[] { ("b7b-chronicle-of-victory", 4), ("b7b-door-of-destinies", 4), ("b7b-vanquishers-banner", 4) }.SelectMany(x => Enumerable.Repeat(ShapePrefix + x.Item1, x.Item2))
            .Concat(Enumerable.Repeat("e10_recruit", 16)).Concat(Enumerable.Repeat("e10_vein", 8)).ToArray(),
        new[] { ("b5-dragonborn", 4), ("b5-takeno", 4), ("e8a-koll-the-forgemaster", 6) }.SelectMany(x => Enumerable.Repeat(ShapePrefix + x.Item1, x.Item2))
            .Concat(Enumerable.Repeat("e10_recruit", 12)).Concat(Enumerable.Repeat("t_sword", 9)).Concat(Enumerable.Repeat("e10_vein", 8)).ToArray(),
        new[] { ("b6a-argentum", 6), ("e10-savage-ventmaw", 5), ("e10-balin", 5) }.SelectMany(x => Enumerable.Repeat(ShapePrefix + x.Item1, x.Item2))
            .Concat(Enumerable.Repeat("e10_recruit", 8)).Concat(Enumerable.Repeat("e10_vein", 12)).Concat(Enumerable.Repeat("forest", 6)).Concat(Enumerable.Repeat("mountain", 6)).ToArray(),
    };
    /// <summary>E9a: what a shape card needs beside it before its ability can be used, in decks with that card only: creature cards leaving
    /// the graveyard (Cyan), historic permanents and a legendary creature (Excalibur), Equipment and a creature (Forge Anew, Bruenor, Kíli).</summary>
    private static readonly Dictionary<string, string[]> ShapePartners = new(StringComparer.Ordinal)
    {
        [ShapePrefix + "e9a-cyan"] = new[] { ShapePrefix + "e9a-cyan", "e9a_shrine", "e9a_shrine", "e9a_shrine", "e9a_shrine", "plains", "plains", "plains", "plains" },
        [ShapePrefix + "e9a-excalibur"] = new[] { "e10_vein", "e10_vein", "e10_vein", "e10_vein", "e10_vein", "e10_vein", ShapePrefix + "e9a-excalibur", ShapePrefix + "e9a-excalibur", ShapePrefix + "e9a-excalibur", ShapePrefix + "e9a-excalibur", "e9a_regent", "e9a_regent", "e9a_regent", "e9a_regent", "e9a_regent", "e9a_regent", "e9a_regent", "e9a_regent", "e9a_blade", "e9a_blade", "t_sword", "t_sword" },
        [ShapePrefix + "e9a-forge-anew"] = new[] { ShapePrefix + "e9a-forge-anew", ShapePrefix + "e9a-forge-anew", "e9a_blade", "e9a_blade", "e9a_blade", "e9a_blade", "e9a_blade", "plains", "plains", "plains" },
        [ShapePrefix + "e9a-bruenor"] = new[] { ShapePrefix + "e9a-bruenor", ShapePrefix + "e9a-bruenor", ShapePrefix + "e9a-bruenor", "e9a_blade", "e9a_blade", "e9a_blade", "e9a_blade" },
        [ShapePrefix + "e9a-kili"] = new[] { "t_sword", "t_sword", "t_sword", "e9a_regent", "e9a_regent" },
        [ShapePrefix + "e9a-puresteel-paladin"] = new[] { ShapePrefix + "e9a-puresteel-paladin", ShapePrefix + "e9a-puresteel-paladin", "e9a_blade", "e9a_blade", "e9a_blade", "plains", "plains" },
        // E9b: with both E9 slices' cards in one pool these were unplayed or unused in the 250 games; copies and lands of their colour
        [ShapePrefix + "b5-scourge"] = Enumerable.Repeat(ShapePrefix + "b5-scourge", 4).Concat(Enumerable.Repeat("mountain", 4)).ToArray(),
        [ShapePrefix + "e7a-chain-reaction"] = Enumerable.Repeat(ShapePrefix + "e7a-chain-reaction", 5).Concat(Enumerable.Repeat("mountain", 6)).ToArray(),
        [ShapePrefix + "e9b-auron"] = Enumerable.Repeat(ShapePrefix + "e9b-auron", 5).Concat(Enumerable.Repeat("plains", 8)).ToArray(),
        [ShapePrefix + "e9b-michiko"] = Enumerable.Repeat(ShapePrefix + "e9b-michiko", 2).Concat(Enumerable.Repeat("plains", 4)).ToArray(),
        [ShapePrefix + "e9b-ori"] = Enumerable.Repeat(ShapePrefix + "e9b-ori", 5).Concat(Enumerable.Repeat("plains", 12)).ToArray(),
        [ShapePrefix + "b6a4-imperial-oath"] = Enumerable.Repeat(ShapePrefix + "b6a4-imperial-oath", 4).Concat(Enumerable.Repeat("plains", 10)).ToArray(),
        [ShapePrefix + "b5-torbran"] = Enumerable.Repeat(ShapePrefix + "b5-torbran", 4).Concat(Enumerable.Repeat("mountain", 6)).ToArray(), // beside Imperial Oath's plains
        // E10: copies, its expensive cards' colours, a tapped creature for Mine-Captain's {Q}
        [ShapePrefix + "e10-savage-ventmaw"] = Enumerable.Repeat(ShapePrefix + "e10-savage-ventmaw", 3).Concat(Enumerable.Repeat("forest", 6)).ToArray(),
        [ShapePrefix + "e10-balin"] = Enumerable.Repeat(ShapePrefix + "e10-balin", 3).Concat(Enumerable.Repeat("mountain", 6)).ToArray(),
        [ShapePrefix + "e10-sphere-of-safety"] = Enumerable.Repeat(ShapePrefix + "e10-sphere-of-safety", 2).ToArray(),
        [ShapePrefix + "e10-duergar-mine-captain"] = Enumerable.Repeat(ShapePrefix + "e10-duergar-mine-captain", 4).ToArray(),
        [ShapePrefix + "e8a-bifur"] = new[] { ShapePrefix + "e8a-bifur", ShapePrefix + "e8a-bifur" }, // the regrouping left these two unplayed
        [ShapePrefix + "e8a-thorin-oakenshield"] = new[] { ShapePrefix + "e8a-thorin-oakenshield", ShapePrefix + "e8a-thorin-oakenshield" },
    };
    /// <summary>E9a: test cards for those decks: a way to return creature cards from the graveyard, a legendary artifact creature, a
    /// legendary Equipment (a second copy goes to the graveyard, 704.5j, where Forge Anew finds it).</summary>
    internal const string E9aPartnerCards = """
        {"schemaVersion":"0.40","cards":[
         {"id":"e9a_shrine","oracleId":"e9a-shrine","name":"E9a Shrine","manaCost":"{1}","types":["Artifact"],"abilities":[{"kind":"activated","costs":[{"cost":"mana","amount":"{1}"},{"cost":"tap"}],"effects":[{"node":"moveZone","destination":"hand","target":{"of":"card","mode":"target","controller":"you","zone":"graveyard","types":["Creature"]}}]}]},
         {"id":"e10_vein","oracleId":"e10-vein","name":"E10 Vein","types":["Land"],"abilities":[{"kind":"activated","costs":[{"cost":"tap"}],"effects":[{"node":"addMana","color":"C","amount":3,"target":{"controller":"you","of":"player"}}]}]},
         {"id":"e10_recruit","oracleId":"e10-recruit","name":"E10 Recruit","manaCost":"{1}","types":["Artifact","Creature"],"subtypes":["Samurai"],"power":2,"toughness":1},
         {"id":"e9a_regent","oracleId":"e9a-regent","name":"E9a Regent","manaCost":"{4}","supertypes":["Legendary"],"types":["Artifact","Creature"],"subtypes":["Golem"],"power":2,"toughness":5},
         {"id":"fz_warded","oracleId":"fz-warded","name":"Warded Bear","manaCost":"{W}","types":["Creature"],"subtypes":["Bear"],"power":2,"toughness":2,"abilities":[{"kind":"ward","costs":[{"cost":"mana","amount":"{1}"}]}]},
         {"id":"fz_strong","oracleId":"fz-strong","name":"Strong Ogre","manaCost":"{1}{R}","types":["Creature"],"subtypes":["Ogre"],"power":4,"toughness":3},
         {"id":"fz_dwarf","oracleId":"fz-dwarf","name":"Test Dwarf","manaCost":"{R}","types":["Creature"],"subtypes":["Dwarf"],"power":2,"toughness":2},
         {"id":"fz_drake","oracleId":"fz-drake","name":"Test Drake","manaCost":"{1}{R}","types":["Creature"],"subtypes":["Dragon"],"power":2,"toughness":2,"keywords":["flying"],"abilities":[{"kind":"activated","costs":[{"cost":"mana","amount":"{1}{R}"}],"effects":[{"node":"pump","power":1,"toughness":0,"duration":"untilEndOfTurn","target":{"self":true}}]}]},
         {"id":"fz_zapper","oracleId":"fz-zapper","name":"Test Zapper","manaCost":"{R}","types":["Creature"],"subtypes":["Goblin"],"power":1,"toughness":1,"abilities":[{"kind":"triggered","trigger":{"on":"entersBattlefield","source":{"self":true}},"effects":[{"node":"damage","amount":1,"target":{"mode":"target","of":"any"}}]}]},
         {"id":"fz_shot","oracleId":"fz-shot","name":"Test Shot","manaCost":"{R}","types":["Instant"],"spell":{"targets":"targetCreature","effects":[{"node":"damage","amount":2,"target":{"mode":"target","of":"permanent","types":["Creature"]}}]}},
         {"id":"e9a_blade","oracleId":"e9a-blade","name":"E9a Blade","manaCost":"{1}","supertypes":["Legendary"],"types":["Artifact"],"subtypes":["Equipment"],"abilities":[{"kind":"keyword","keyword":"equip","costs":[{"cost":"mana","amount":"{1}"}]}]}]}
        """;
    internal static List<string> ShapeIds => ShapePool().Select(d => d.Id).ToList();
    /// <summary>Every n-th card, so each group mixes the batches; two copies, three from mana value 4, five from 6 (single copies left cards unplayed).</summary>
    private static IEnumerable<string> ShapeGroup(int k, bool later = false)
    {
        List<CardDefinition> Pool(bool later) => ShapePool().Where(d => !d.Id.StartsWith(HiddenShapes, StringComparison.Ordinal) && !d.Id.StartsWith(MonarchShapes, StringComparison.Ordinal) && !d.Id.StartsWith(SneakShapes, StringComparison.Ordinal) && !d.Id.StartsWith(StackCopyShapes, StringComparison.Ordinal) && !d.Id.StartsWith(AttackDutyShapes, StringComparison.Ordinal) && !d.Id.StartsWith(DescribedShapes, StringComparison.Ordinal) && !d.Id.StartsWith(ComposedShapes, StringComparison.Ordinal) && !d.Id.StartsWith(GroupShapes, StringComparison.Ordinal) && !d.Id.StartsWith(ChooseShapes, StringComparison.Ordinal) && !d.Id.StartsWith(SagaShapes, StringComparison.Ordinal) && !d.Id.StartsWith(PrepareShapes, StringComparison.Ordinal) && !d.Id.StartsWith(ClassShapes, StringComparison.Ordinal) && !d.Id.StartsWith(RiftShapes, StringComparison.Ordinal) && !d.Id.StartsWith(WalkerShapes, StringComparison.Ordinal) && !d.Id.StartsWith(WardShapes, StringComparison.Ordinal) && !d.Id.StartsWith(ModesShapes, StringComparison.Ordinal) && !d.Id.StartsWith(XShapes, StringComparison.Ordinal) && !d.Id.StartsWith(ConvokeShapes, StringComparison.Ordinal) && !d.Id.StartsWith(AuraShapes, StringComparison.Ordinal) && !d.Id.StartsWith(ExileShapes, StringComparison.Ordinal) && !d.Id.StartsWith(FreeCastShapes, StringComparison.Ordinal) && !d.Id.StartsWith(WaysShapes, StringComparison.Ordinal) && !d.Id.StartsWith(MixShapes, StringComparison.Ordinal) && !d.Id.StartsWith(PayXShapes, StringComparison.Ordinal) && !d.Id.StartsWith(BannerShapes, StringComparison.Ordinal) && !d.Id.StartsWith(CopyTokenShapes, StringComparison.Ordinal) && !d.Id.StartsWith(CombatShapes, StringComparison.Ordinal) && !d.Id.StartsWith(TypesShapes, StringComparison.Ordinal)).Where(d => LaterGroups.Any(x => d.Id.StartsWith(x, StringComparison.Ordinal)) == later).ToList();
        List<CardDefinition> g;
        if (later)
        {
            var mine = Pool(true); int n = (mine.Count + ShapeGroupSize - 1) / ShapeGroupSize;
            k %= n + UsedGroups.Length;
            if (k >= n) return UsedGroups[k - n];
            g = mine.Where((_, i) => i % n == k).ToList();
        }
        else
        {
            var old = Pool(false); int n = (old.Count + ShapeGroupSize - 1) / ShapeGroupSize;
            g = old.Where((_, i) => i % n == k % n).ToList();
        }
        return g.SelectMany(d => Enumerable.Repeat(d.Id, (d.Cost?.Total ?? 0) switch { _ when d.Id == ShapePrefix + "b5-takeno" => 9, >= 6 => 5, >= 4 => 3, _ => 2 }))
            .Concat(g.SelectMany(d => ShapePartners.TryGetValue(d.Id, out var with) ? with : Array.Empty<string>()))
            .Concat(Enumerable.Repeat("mountain", g.Any(d => d.Cost is { Red: >= 3 }) ? 14 : 0)) // {R}{R}{R}: the bots tap at random
            .Concat(Enumerable.Repeat("plains", g.Any(d => d.Cost is { Total: >= 7, White: >= 2 }) ? 14 : 0)); // E9b: Ori
    }
    internal static IEnumerable<CardDefinition> Batch4Pool()
    {
        var want = new HashSet<string>(Batch4EvenIds.Concat(Batch4OddIds), StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var db in new[] { Batch4DamageTests.Db(), Batch4AttackCostTests.Db(), Batch4CastTests.Db(), Batch4ManaTests.Db(), Batch4CombatTests.Db(),
                     Batch4ThorinTests.Db(), Batch4GraveyardTests.Db(), Batch4ChannelTests.Db(), Batch4MyriadTests.Db(), Batch4BlockTests.Db() })
            foreach (var d in db.All.Where(d => want.Contains(d.Id.Split("::")[0]) && seen.Add(d.Id))) yield return d;
    }
    /// <summary>0.3.38: card batch 3 in the 1000 games (seed % 8 == 3); `Batch3SeatIds` go on alternate seats.</summary>
    internal static readonly string[] Batch3FuzzIds = { "b3_dwalin", "b3_fili", "b3_orb", "b3_dragon", "b3_dwarf", "b3_incubator", "b3_orchard", "b3_prairie",
        "b3_verge", "b3_temple", "b3_seating", "b3_masterwork", "b3_path", "b3_pm_fs", "b3_pm_haste" };
    internal static readonly string[] Batch3SeatIds = { "b3_authority", "b3_rland" };
    internal static readonly string[] Batch1FuzzIds = { "b1_hoh", "b1_greaves", "b1_regalia", "b1_boots", "b1_wrench", "b1_shield" };
    internal static readonly string[] Batch2FuzzIds = { "b2_dwalin", "b2_cathars", "b2_infantry", "b2_skald", "b2_thunderbreak", "b2_exemplar", "b2_gimli", "b2_wrathful", "b2_soulcleaver", "b2_mine", "b2_pumpfoe" };
    internal static int RunDigest(string? path, bool hideNewOffers = false, bool excludeMultiType = false, bool excludeBatch1 = false, bool excludeBatch2 = false, bool excludeBatch3 = false,
        bool restore0339 = false, bool restore0340 = false, bool excludeBatch4 = false, bool restore0341 = false, bool excludeShapes = false, ulong from = 0, ulong to = 1000)
    {
        TestExcludeShapes = excludeShapes || restore0341;
        TestExcludeBatch4 = excludeBatch4 || restore0341; // 0.3.42: 0.3.41's pool (its paths are unchanged without the batch's cards)
        // 0.3.41 (O-48): the 0.3.40 block legality (D7 M1 and menace attackers listed for a lone blocker), for the digest proof.
        GameEngine.TestBlockAblation = restore0340 ? GameEngine.BlockAblation.AcceptShortMenace | GameEngine.BlockAblation.ListShortMenace : GameEngine.BlockAblation.None;
        // 0.3.40 (D75): the 0.3.39 source set and order, and no cast refusal (the digest proof).
        GameEngine.TestTreasureAblation = restore0339 ? GameEngine.TreasureAblation.Restore0339 : GameEngine.TreasureAblation.None;
        TestExcludeMultiType = excludeMultiType;
        TestExcludeBatch1 = excludeBatch1;
        TestExcludeBatch2 = excludeBatch2;
        TestExcludeBatch3 = excludeBatch3;
        GameEngine.TestHideAffordableOffers = hideNewOffers; // the digest proof: the priority request as before 0.3.32
        var lines = new System.Text.StringBuilder();
        long events = 0;
        OnGameEnd = (seed, eng) =>
        {
            var hex = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(GameSerialization.LogToJson(eng.Log.ToList()))));
            events += eng.Log.Count;
            lines.Append($"{seed} {eng.Log.Count} {hex}\n");
        };
        try
        {
            for (ulong seed = from; seed < to; seed++)
                try { RunOneManaAwareSeed(seed); }
                catch (Exception e) { throw new InvalidOperationException($"fuzz-digest: seed {seed} threw", e); } // name the seed
        }
        finally { OnGameEnd = null; GameEngine.TestBlockAblation = GameEngine.BlockAblation.None; GameEngine.TestTreasureAblation = GameEngine.TreasureAblation.None; GameEngine.TestHideAffordableOffers = false; TestExcludeMultiType = false; TestExcludeBatch1 = false; TestExcludeBatch2 = false; TestExcludeBatch3 = false; TestExcludeBatch4 = false; TestExcludeShapes = false; }
        var text = lines.ToString();
        if (path != null) System.IO.File.WriteAllText(path, text);
        Console.WriteLine($"allocated={GC.GetTotalAllocatedBytes(true) >> 10} KB events={events} file-sha256={Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))}");
        return 0;
    }

    /// <summary>0.3.41 (O-48, review change 2): runs each of the 1000 digest games with the 0.3.40 block legality and with 0.3.41's,
    /// and for each game whose log differs, names the first differing log index and checks that it is a blocker declaration at
    /// which the 0.3.40 run had a "menace-short" point: an attacker needing N blockers with 1..N-1 creatures able to block it, or a
    /// lone block on it left standing. Everything after that index follows from it (the game is deterministic from its log).
    /// Prints one line per changed game and a RESULT line; exit 1 if any changed game's first difference is anywhere else.</summary>
    internal static int RunMenaceDiff(string? path, ulong first = 0, ulong count = 1000, bool verbose = false)
    {
        var lines = new System.Text.StringBuilder();
        int changed = 0, bad = 0;
        static List<string> Ser(List<GameEvent> log) => log.Select(ev => GameSerialization.LogToJson(new List<GameEvent> { ev })).ToList();
        List<GameEvent>? oldEv = null, newEv = null;
        for (ulong seed = first; seed < first + count; seed++)
        {
            var points = new Dictionary<int, (int ReqId, string What)>(); // log count at the request -> (its request id, why)
            List<string>? oldLog = null, newLog = null; oldEv = newEv = null;
            try
            {
                GameEngine.TestBlockAblation = GameEngine.BlockAblation.AcceptShortMenace | GameEngine.BlockAblation.ListShortMenace;
                OnBlockersRequest = (eng, dbr) =>
                {
                    var c = eng.State.Combat;
                    if (c == null) return;
                    foreach (var a in c.Attackers)
                    {
                        if (a.RemovedFromCombat || !eng.State.Objects.TryGetValue(a.AttackerId, out var ao)) continue;
                        int min = eng.MinimumBlockers(ao);
                        if (min < 2) continue;
                        int standing = c.Blockers.Count(b => b.AttackerId == a.AttackerId);
                        int able = a.DefenderPlayerIndex == dbr.PlayerIndex ? eng.AbleBlockerCount(a.AttackerId, dbr.PlayerIndex) : 0;
                        if ((standing >= 1 && standing < min) || (able >= 1 && able < min))
                            points[eng.Log.Count] = (dbr.RequestId, $"attacker #{a.AttackerId} needs {min}: {able} able, {standing} standing; defender seat {dbr.PlayerIndex}");
                    }
                };
                OnGameEnd = (_, e) => oldEv = e.Log.ToList();
                RunOneManaAwareSeed(seed);
                GameEngine.TestBlockAblation = GameEngine.BlockAblation.None;
                OnBlockersRequest = null;
                OnGameEnd = (_, e) => newEv = e.Log.ToList();
                RunOneManaAwareSeed(seed);
            }
            finally { OnGameEnd = null; OnBlockersRequest = null; GameEngine.TestBlockAblation = GameEngine.BlockAblation.None; }
            if (GameSerialization.LogToJson(oldEv!) == GameSerialization.LogToJson(newEv!)) continue;
            oldLog = Ser(oldEv!); newLog = Ser(newEv!);
            changed++;
            int i = 0;
            while (i < oldLog!.Count && i < newLog!.Count && oldLog[i] == newLog[i]) i++;
            string Kind(List<string> l) => i < l.Count ? System.Text.RegularExpressions.Regex.Match(l[i], "\"(\\$type|kind|Kind|type)\"\\s*:\\s*\"([^\"]+)\"").Groups[2].Value : "(end)";
            // A menace block's events: from the request (its log count) to the DecisionLoggedEvent of that request, the blockers
            // declaration and that decision record are the only events whose difference counts as "at the menace block".
            static bool BlockEvent(List<GameEvent> l, int k, int reqId) => k < l.Count && (l[k] is BlockersDeclaredEvent
                || l[k] is DecisionLoggedEvent { Request: DeclareBlockersRequest r } && r.RequestId == reqId);
            string? at = null;
            foreach (var (p0, pt) in points)
            {
                if (p0 > i) continue;
                int end = oldEv!.FindIndex(p0, ev => ev is DecisionLoggedEvent { Request: DeclareBlockersRequest r } && r.RequestId == pt.ReqId);
                if (end >= i && BlockEvent(oldEv!, i, pt.ReqId) && BlockEvent(newEv!, i, pt.ReqId)) { at = pt.What; break; }
            }
            bool ok = at != null;
            if (!ok) bad++;
            if (verbose)
            {
                lines.Append($"points: {string.Join("; ", points.Select(kv => kv.Key + "=" + kv.Value.What))}\n");
                for (int k = Math.Max(0, i - 3); k <= i + 1; k++)
                {
                    if (k < oldLog.Count) lines.Append($"old[{k}] {oldLog[k][..Math.Min(600, oldLog[k].Length)]}\n");
                    if (k < newLog.Count) lines.Append($"new[{k}] {newLog[k][..Math.Min(600, newLog[k].Length)]}\n");
                }
            }
            lines.Append($"{seed} first-diff {i} of {oldLog.Count}/{newLog!.Count} old={Kind(oldLog)} new={Kind(newLog)} {(ok ? "menace-short: " + at : "NOT AT A MENACE-SHORT BLOCK")}\n");
        }
        lines.Append($"RESULT menace-diff: {changed} of {count} games changed, {changed - bad} first differ at a menace-short blocker declaration, {bad} elsewhere\n");
        if (path != null) System.IO.File.WriteAllText(path, lines.ToString());
        Console.Write(lines.ToString());
        return bad == 0 ? 0 : 1;
    }
}
