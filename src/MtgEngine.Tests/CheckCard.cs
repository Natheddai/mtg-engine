using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Collections.Immutable;
// Headless `check-card` command: load card(s) from a DSL file overlaid on the
// stage set (lands, grizzly, murder), run a scripted smoke scenario per card
// (cast it, or trigger it), and report pass | fail | unsupported with a reason.
// No per-card code: the scenario is driven entirely by the card's data
// (kind, costs, spell targets/effects, trigger events).
using System.Text.Json;

namespace MtgEngine.Tests;

public static class CheckCard
{
    public sealed record CheckResult(string Card, string Outcome, string Reason, string? Cause = null);

    /// <summary>Run the smoke check on DSL JSON (a doc or single card). Testable core.
    /// A card may carry an "expect" object (test-file only, stripped before
    /// shipping) with semantic assertions: draws (int total), lifeGained (int
    /// total, controller), lifeLost (int total, opponents of the caster),
    /// targetDestroyed (bool), triggerPlaced (bool).
    /// Unknown expect keys fail loudly.</summary>
    public static string RunJson(string dslJson)
    {
        bool att0 = TestHelpers.AutoAnswerTriggerTargets;
        TestHelpers.AutoAnswerTriggerTargets = true; // 0.3.38 (§7.2): the smoke answers a trigger's target question
        try { return RunJsonInner(dslJson); }
        finally { TestHelpers.AutoAnswerTriggerTargets = att0; }
    }

    private static string RunJsonInner(string dslJson)
    {
        var results = new List<CheckResult>();
        var expects = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var overlay = DslLoader.LoadFromJson(dslJson);
            try
            {
                using var doc = JsonDocument.Parse(dslJson);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("cards", out var arr)
                    && arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var c in arr.EnumerateArray())
                        if (c.ValueKind == JsonValueKind.Object
                            && c.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                            && c.TryGetProperty("expect", out var ex) && ex.ValueKind == JsonValueKind.Object)
                            expects[idEl.GetString()!] = ex.GetRawText();
                }
                else if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("expect", out var single)
                    && single.ValueKind == JsonValueKind.Object
                    && root.TryGetProperty("id", out var sid) && sid.ValueKind == JsonValueKind.String)
                    expects[sid.GetString()!] = single.GetRawText();
            }
            catch { /* expect extraction is best-effort; loader verdict stands */ }
            // Overlay onto the stage set (lands, grizzly, murder): candidate ids win.
            var merged = TestHelpers.Cards().All.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var d in overlay.All) merged[d.Id] = d;
            foreach (var h in CheckCardHelpers.Build(overlay.All.Where(d => d.Supported))) merged[h.Id] = h; // 0.3.37 (A1/A2): helpers
            var db = new CardDatabase(merged.Values);
            foreach (var def in overlay.All)
            {
                if (def.AdventureOf != null || def.PrepareOf != null) continue; // D119: a prepare spell likewise; F (716.2c): an Adventure is part of its card, reported with it
                expects.TryGetValue(def.Id, out var expectRaw);
                var res = Smoke(db, def, expectRaw);
                foreach (var (half, what) in new[] { (def.AdventureId, "adventure"), (def.PrepareId, "prepare spell") })
                if (res.Outcome == "pass" && half is string aid && db.TryGet(aid, out var adv) && adv != null)
                {
                    // F: the Adventure's spell gets its own smoke run (as a spell), and the card passes only if both do.
                    var ar = Smoke(db, adv, null);
                    res = ar.Outcome == "pass" ? res with { Reason = res.Reason + "; " + what + ": " + ar.Reason }
                        : new CheckResult(def.Id, ar.Outcome, what + ": " + ar.Reason, ar.Cause);
                }
                results.Add(res);
            }
        }
        catch (Exception ex)
        {
            results.Add(new CheckResult("?", "fail", "load: " + ex.Message + (Environment.GetEnvironmentVariable("MTG_TRACE") != null ? ex.StackTrace : "")));
        }
        var report = new Dictionary<string, object>
        {
            ["engine"] = EngineVersion.Current,
            ["dsl"] = DslVersion.Supported,
            ["results"] = results.Select(r =>
            {
                var d = new Dictionary<string, string> { ["card"] = r.Card, ["outcome"] = r.Outcome, ["reason"] = r.Reason };
                if (r.Cause != null) d["cause"] = r.Cause;   // 0.3.0: RejectionCauses value, only for cards the v0.6 checker rejected
                return d;
            }).ToList(),
        };
        return JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>CLI entry: check-card &lt;file&gt;. Prints the report; 0 pass / 2 unsupported / 1 fail.</summary>
    public static int RunFile(string path)
    {
        string json;
        try { json = File.ReadAllText(path); }
        catch (Exception ex) { Console.WriteLine("{\"outcome\":\"fail\",\"reason\":\"read: " + ex.Message + "\"}"); return 1; }
        string report = RunJson(json);
        Console.WriteLine(report);
        using var doc = JsonDocument.Parse(report);
        bool fail = false, unsup = false;
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
        {
            string o = r.GetProperty("outcome").GetString() ?? "";
            if (o == "fail") fail = true;
            else if (o == "unsupported") unsup = true;
        }
        return fail ? 1 : unsup ? 2 : 0;
    }

    private static CheckResult Smoke(CardDatabase db, CardDefinition def, string? expectRaw)
    {
        if (!def.Supported) return new CheckResult(def.Id, "unsupported", def.UnsupportedReason ?? "unsupported", def.UnsupportedCause);
        try
        {
            string detail;
            // 0.3.33 (ruling 5d9d7e3): an ordered check on the printed type set, no main type. Land first (305.9: an Artifact Land
            // or a Land Creature is played, never cast), then Creature (an Artifact/Enchantment Creature is cast as a creature), then
            // the spells, then the other permanents.
            if (def.FrontFaceOf is string front) // 0.3.38 (D73, 712.8): a back face is never played or cast: reached by transforming
            {
                if (expectRaw != null) throw new Exception("expect blocks are supported for spells and creatures only");
                detail = SmokeBackFace(db, def, front);
            }
            else if (CheckModes.Applies(def)) // D95: once for each mode, and with and without the gift
            {
                detail = "smoke scenario completed; state valid" + CheckModes.Run(db, def);
                if (!def.IsSpell)
                {
                    var plain = CheckModes.FirstModes(def);
                    var r = Smoke(new CardDatabase(db.All.Where(d => d.Id != def.Id).Append(plain)), plain, expectRaw);
                    if (r.Outcome != "pass") return r;
                    detail += "; " + r.Reason;
                }
            }
            else if (def.IsLand)
            {
                if (expectRaw != null) throw new Exception("expect blocks are supported for spells and creatures only");
                detail = "smoke scenario completed; state valid" + SmokeLand(db, def);
            }
            else if (def.IsCreature) detail = SmokeCreature(db, def, expectRaw);
            else if (def.IsSpell) detail = (CheckDescribed.Spell(def) || CheckComposed.Spell(def)) && expectRaw == null ? "smoke scenario completed (its stage below); state valid" : SmokeSpell(db, def, expectRaw); // D127
            else if (def.IsArtifact || def.IsEnchantment || def.IsPlaneswalker) // D107: a planeswalker uses every loyalty ability, one a turn
            {
                if (expectRaw != null) throw new Exception("expect blocks are supported for spells and creatures only");
                detail = SmokeArtifact(db, def);
            }
            else return new CheckResult(def.Id, "fail", $"types [{string.Join(", ", def.Types ?? new List<string>())}] have no smoke driver");
            return new CheckResult(def.Id, "pass", detail + CheckModes.RunConvoke(db, def) + CheckStatTarget.Run(db, def) + CheckDescribed.Run(db, def) + CheckComposed.Run(db, def) + CheckPlayFromExile.Run(db, def) + CheckCastFree.Run(db, def) + CheckCastWays.Run(db, def)); // D97, D99, D100
        }
        catch (EnteredThenLeft ok) { return new CheckResult(def.Id, "pass", ok.Message); }
        catch (Exception ex)
        {
            return new CheckResult(def.Id, "fail", ex.Message + (Environment.GetEnvironmentVariable("MTG_TRACE") != null ? " @ " + ex.StackTrace : ""));
        }
    }

    // --- stage ---

    private static readonly List<string> OppDeck =
        new List<string>(TestHelpers.Deck(("swamp", 10), ("forest", 10), ("grizzly", 2), ("murder", 2)));

    private static string LandFor(ManaCost? cost)
    {
        if (cost != null)
        {
            if (cost.White > 0) return "plains";
            if (cost.Blue > 0) return "island";
            if (cost.Black > 0) return "swamp";
            if (cost.Red > 0) return "mountain";
            if (cost.Green > 0) return "forest";
        }
        return "forest";
    }

    private static GameEngine NewGame(CardDatabase db, List<string> myDeck, ulong seed, List<string>? commanders = null, List<string>? oppDeck = null,
        string? commandZoneCommander = null)
        => GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = 2,
            Decklists = new List<List<string>> { myDeck, new List<string>(oppDeck ?? OppDeck) },
            Seed = seed,
            Cards = db,
            CommanderDefIds = commanders,
            // 0.3.37 (A1): command-zone mode (903.6) when an equip quality names a commander, so the host is a commander object.
            CommandZone = commandZoneCommander == null ? null : new() { new() { commandZoneCommander }, new() },
        });

    /// <summary>0.3.37 (A1): cast player 0's commander from the command zone (903.8) and return it on the battlefield.</summary>
    private static int SetupCommanderFromCommandZone(GameEngine eng, string defId)
    {
        int t0 = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1
            && e.State.ActivePlayer == 0 && e.Pending is PriorityActionRequest);
        EnsureMana(eng, 0, Total(eng, 0, eng.Cards.Get(defId)));
        var cmd = eng.State.Objects.Values.FirstOrDefault(o => o.Zone == Zone.Command && o.OwnerIndex == 0 && o.DefinitionId == defId)
            ?? throw new Exception("commander not in the command zone");
        var pr = (PriorityActionRequest)eng.Pending!;
        var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.CastSpell, cmd.Id));
        if (!r.Ok) throw new Exception("casting the commander: " + r.Rejection?.Reason);
        if (eng.Pending is ManaPaymentRequest mr) eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, 0, null));
        TestHelpers.ResolveAll(eng);
        return eng.State.Battlefield.FirstOrDefault(id => eng.State.Objects[id].DefinitionId == defId && eng.State.Objects[id].ControllerIndex == 0) is int id and > 0
            ? id : throw new Exception("commander did not enter");
    }

    private static List<string>? CommandersFor(CardDefinition def)
        => (def.Triggers ?? Enumerable.Empty<TriggerDef>()).Any(t => t.RequiresCommander)
            || (def.Statics ?? Enumerable.Empty<StaticDef>()).Any(s => s.WhileRequiresCommander)
            || (def.Replacements ?? Enumerable.Empty<ReplacementDef>()).Any(r => r.WhileRequiresCommander)
            ? new List<string> { def.Id, null! /* W1: seat 1 has no commander; NewGame skips a null entry (name mode, O-24) */ } : null;

    // --- J item 4 (ruling a47c668): smoke mana for the card's own cost ---
    // The stage used to stock one basic (the cost's first colour) and cast after a fixed ramp, so a multicolour, {C} or
    // 5+-mana card failed with "Cast mana failed" (compiler f68f4f4: 297 cards). Now the deck stocks a basic for every
    // coloured pip (Wastes for {C}), each turn plays the land the cost still needs most, and every cast of the card waits
    // until the exact cost is payable. A one-colour cost stocks exactly what it did before (same decks, same logs).

    private static readonly (ManaColor Color, string Land)[] Basics =
    {
        (ManaColor.White, "plains"), (ManaColor.Blue, "island"), (ManaColor.Black, "swamp"),
        (ManaColor.Red, "mountain"), (ManaColor.Green, "forest"), (ManaColor.Colorless, "wastes"),
    };

    /// <summary>The smoke deck's lands for <paramref name="cost"/>: <paramref name="n"/> lands, every pip colour stocked
    /// (at least 3 each, the rest shared by pips, ties to the first colour); a one-colour or colourless cost keeps the old
    /// single basic.</summary>
    /// <summary>0.3.38 (107.4e, D72): the lands for a cost with hybrid symbols are stocked for one way to pay it, the payment with
    /// the most coloured pips ({R/W}: R; {2/W}: W); the payment itself still goes through the engine's own hybrid choice.</summary>
    internal static ManaCost? Stockable(ManaCost? cost)
        => cost?.Hybrid == null ? cost
            : cost.Resolutions().Select(r => r.Cost).OrderByDescending(c => c.White + c.Blue + c.Black + c.Red + c.Green + c.Colorless).First();

    internal static (string, int)[] Lands(ManaCost? cost, int n)
    {
        cost = Stockable(cost);
        var need = Basics.Where(b => cost != null && cost.ForColor(b.Color) > 0).ToList();
        if (need.Count <= 1 && (need.Count == 0 || need[0].Color != ManaColor.Colorless)) return new[] { (LandFor(cost), n) };
        int pips = need.Sum(b => cost!.ForColor(b.Color));
        var counts = need.Select(b => Math.Max(3, n * cost!.ForColor(b.Color) / pips)).ToArray();
        // Generic-only remainder (a {C}{C}{2} cost) gets a coloured filler so generic is never short.
        int sum = counts.Sum();
        if (sum < n) counts[0] += n - sum;
        else for (int i = counts.Length - 1; sum > n && i >= 0; i--) { int cut = Math.Min(counts[i] - 3, sum - n); counts[i] -= cut; sum -= cut; }
        return need.Select((b, i) => (b.Land, counts[i])).ToArray();
    }

    /// <summary>Ruling 8e30398 (checker): the lands to stock for a card whose activated ability costs a colour its own cost
    /// lacks (Leonin Sun Standard, {2} with "{1}{W}: ..."): every colour either cost needs, at the larger count, and the larger
    /// generic. Only the first ability is activated by the smoke stage.</summary>
    internal static ManaCost? StockCost(CardDefinition def)
    {
        var a = def.Cost;
        var b = def.Activated is { Count: > 0 } acts ? acts[0].Costs.Mana : null;
        if (b == null) return a;
        if (a == null) return b;
        return new ManaCost(Math.Max(a.White, b.White), Math.Max(a.Blue, b.Blue), Math.Max(a.Black, b.Black), Math.Max(a.Red, b.Red),
            Math.Max(a.Green, b.Green), Math.Max(a.Colorless, b.Colorless), Math.Max(a.Generic, b.Generic));
    }

    /// <summary>0.3.21 (ruling d4391ad): what the smoke stage stocks for a cast: the engine's own total (`Costs.SpellTotal`, cost
    /// modifiers included: a self reduction stocks less, an increase more), not the printed cost.</summary>
    internal static ManaCost Total(GameEngine eng, int player, CardDefinition def)
        => Costs.SpellTotal(eng.State, eng.Cards, player, def, System.Collections.Immutable.ImmutableArray<Target>.Empty);

    private static List<string> LandDeck(ManaCost? cost, int n)
        => TestHelpers.Deck(Lands(cost, n));

    private static ManaColor? ColorOfBasic(GameEngine eng, int id)
    {
        var def = eng.Cards.Get(eng.State.Objects[id].DefinitionId);
        foreach (var b in Basics) if (string.Equals(def.Id, b.Land, StringComparison.OrdinalIgnoreCase)) return b.Color;
        return null;
    }

    /// <summary>Play the land in hand whose colour <paramref name="cost"/> still lacks most (counting the player's lands on
    /// the battlefield); else the first land, as before.</summary>
    private static void PlayNeededLand(GameEngine eng, int player, ManaCost cost)
    {
        cost = Stockable(cost)!;
        TestHelpers.AutoHandleNonPriority(eng);
        if (eng.Pending is not PriorityActionRequest pr || pr.PlayerIndex != player) return;
        var plays = pr.Available.Where(a => a.Type == PriorityActionType.PlayLand).ToList();
        if (plays.Count == 0) return;
        var have = eng.State.Battlefield.Where(id => eng.State.Objects[id].ControllerIndex == player)
            .Select(id => ColorOfBasic(eng, id)).Where(c => c != null).GroupBy(c => c!.Value).ToDictionary(g => g.Key, g => g.Count());
        int Lack(AvailableAction a)
        {
            var c = ColorOfBasic(eng, a.CardObjectId);
            return c == null ? -1 : cost.ForColor(c.Value) - have.GetValueOrDefault(c.Value);
        }
        var pick = plays.OrderByDescending(Lack).First(); // OrderBy is stable: ties keep the engine's offer order
        if (Lack(pick) <= 0) pick = plays[0];
        var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, player, PriorityActionType.PlayLand, pick.CardObjectId));
        if (!r.Ok) throw new Exception("smoke land play: " + r.Rejection?.Reason);
    }

    /// <summary>At the player's main phase, holding priority with <paramref name="cost"/> in the pool: ramp turn by turn
    /// (playing the needed land) until the lands pay the exact cost, colours included.</summary>
    /// <summary>0.3.38 (§7.1, 307.1): an instant or a card with flash may be cast any time the smoke holds priority; anything else
    /// only in its controller's main phase with an empty stack.</summary>
    private static bool CanCastAnyTime(CardDefinition d)
        => d.Types?.Contains("Instant") == true || (d.Keywords != null && d.Keywords.Contains(Keywords.Flash));
    /// <summary>0.3.38 (§7.1, 307.1): resolve the stack, staying in (or returning to) <paramref name="player"/>'s main phase with
    /// priority. Mana already in the pool stays if the step does not change.</summary>
    private static void SorceryTime(GameEngine eng, int player)
    {
        for (int i = 0; i < 4; i++)
        {
            if (eng.State.Stack.IsEmpty && eng.State.ActivePlayer == player && eng.State.Step is TurnStep.Main1 or TurnStep.Main2
                && eng.Pending is PriorityActionRequest pr && pr.PlayerIndex == player) return;
            TestHelpers.ResolveAll(eng);
            if (!(eng.State.ActivePlayer == player && eng.State.Step is TurnStep.Main1 or TurnStep.Main2)) TestHelpers.GoToMainFor(eng, player);
            TestHelpers.AutoHandleNonPriority(eng);
        }
        throw new Exception($"no sorcery timing for player {player} (step {eng.State.Step}, stack {eng.State.Stack.Length})");
    }

    private static void EnsureMana(GameEngine eng, int player, ManaCost cost)
    {
        for (int i = 0; i < 16; i++)
        {
            TestHelpers.GoToMainFor(eng, player);
            SorceryTime(eng, player); // 0.3.38 (307.1): an empty stack before the land drop and the cast
            PlayNeededLand(eng, player, cost);
            TestHelpers.PlayLandThenTapAll(eng, player);
            if (eng.State.Players[player].Mana.CanPay(cost)) return;
            if (eng.State.IsGameOver) break;
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        }
        throw new Exception($"could not assemble {cost} for player {player}");
    }

    /// <summary>Smoke-side SetupCreature for a permanent with a real cost: the same steps (next own turn, draw it), then
    /// <see cref="EnsureMana"/> for its own cost before the cast.</summary>
    private static int SetupPaid(GameEngine eng, int player, string defId)
    {
        int t0 = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1
            && e.State.ActivePlayer == player && e.Pending is PriorityActionRequest);
        TestHelpers.GoToMainFor(eng, player);
        TestHelpers.DrawUntilHas(eng, player, defId, 1);
        EnsureMana(eng, player, Total(eng, player, eng.Cards.Get(defId)));
        var before = new HashSet<int>(eng.State.Battlefield);
        int mark = eng.Log.Count;
        int c = TestHelpers.HandCardOf(eng, player, defId);
        if (c < 0) throw new Exception($"never drew {defId}");
        if (!CanCastAnyTime(eng.Cards.Get(defId))) SorceryTime(eng, player); // 0.3.38 (307.1)
        TestHelpers.Cast(eng, player, c);
        TestHelpers.ResolveAll(eng);
        foreach (var id in eng.State.Battlefield)
            if (!before.Contains(id) && eng.State.Objects[id].DefinitionId == defId && eng.State.Objects[id].ControllerIndex == player) return id;
        EnteredThenLeft.ThrowIf(eng, defId, mark);
        throw new Exception($"{defId} did not enter.");
    }

    private static void Validate(GameEngine eng) => FuzzTests.ValidateState(eng);

    /// <summary>Smoke-side mirror of the engine's fixed player sets (2-player smoke games).</summary>
    private static List<int> FixedSet(string? sel, int caster) => sel switch
    {
        "you" => new List<int> { caster },
        "eachOpponent" => new List<int> { 1 - caster },
        "eachPlayer" => new List<int> { 0, 1 },
        _ => new List<int>(),
    };

    private static int LifeSnapshot(int p, int lifeBefore, int oppLifeBefore)
        => p == 0 ? lifeBefore : oppLifeBefore;

    // --- scenarios ---

    private static string SmokeLand(CardDatabase db, CardDefinition def)
    {
        var eng = NewGame(db, TestHelpers.Deck((def.Id, 24)), 1001);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.GoToMainFor(eng, 0);
        int hid = TestHelpers.HandCardOf(eng, 0, def.Id);
        if (hid < 0) throw new Exception("land never drawn");
        TestHelpers.PlayLand(eng, 0, hid);
        TestHelpers.AutoHandleNonPriority(eng); // E10: "as this enters, choose ..." (614.12) is answered before the land is there
        int me = eng.State.Battlefield.FirstOrDefault(id => eng.State.Objects[id].DefinitionId == def.Id, -1);
        if (me < 0) throw new Exception("land did not enter the battlefield");
        Validate(eng);
        string entry = EntryCheck(eng, def, me);
        return entry + ManaCheck(eng, def, me) + HandSizeCheck(eng, def);
    }

    /// <summary>0.3.45 (E4 review finding, ruling batch5): a land with `noMaximumHandSize` (Reliquary Tower; 402.2, 514.1): with it on
    /// the battlefield its controller has no maximum hand size and the opponent keeps seven.</summary>
    internal static bool TestNoHandSizeCheckAblation;
    private static string HandSizeCheck(GameEngine eng, CardDefinition def)
    {
        if (TestNoHandSizeCheckAblation || def.RuleStatics?.Any(r => r.Node == "noMaximumHandSize") != true) return "";
        if (eng.MaxHandSize(0) != null) throw new Exception($"noMaximumHandSize: controller's maximum hand size is {eng.MaxHandSize(0)}, expected none (402.2)");
        if (eng.MaxHandSize(1) != 7) throw new Exception($"noMaximumHandSize: opponent's maximum hand size is {eng.MaxHandSize(1)?.ToString() ?? "none"}, expected 7");
        return "; no maximum hand size (you), seven (opponent)";
    }

    /// <summary>0.3.38 (D73, 712.8, 701.27): a transforming double-faced card's back face: the front is cast, then turned over
    /// (the stage's transform hook, as another effect would); the permanent must be the same object with the back face up. A land
    /// back face gets the mana check; every other activated ability is activated once (mana ramped to its cost) and resolved.
    /// ValidateState throughout.</summary>
    private static string SmokeBackFace(CardDatabase db, CardDefinition def, string frontId)
    {
        if (!db.TryGet(frontId, out var frontDef) || frontDef == null) throw new Exception($"back face: front {frontId} not in the file");
        var eng = NewGame(db, LandDeck(StockCost(frontDef), 16).Concat(TestHelpers.Deck((frontId, 4))).ToList(), 2105);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        int me = SetupPaid(eng, 0, frontId);
        if (!eng.State.Battlefield.Contains(me)) throw new Exception("front face did not enter");
        eng.TestTransform(me);
        var o = eng.State.Objects[me];
        if (o.Zone != Zone.Battlefield || !o.Transformed || o.DefinitionId != def.Id) throw new Exception("the front did not turn over to this back face");
        Validate(eng);
        var parts = new List<string> { "transformed from the front" };
        if (def.IsLand) { string m = ManaCheck(eng, def, me); if (m.Length > 0) parts.Add(m.TrimStart(';', ' ')); }
        var acts = (def.Activated ?? new List<ActivatedDef>()).ToList();
        foreach (var act in acts)
        {
            ActivatedAbilityTests.NextMain(eng, 0);
            if (eng.State.Objects[me].Zone != Zone.Battlefield) throw new Exception("back face left the battlefield");
            if (act.Costs.Mana is { IsZero: false } am) EnsureMana(eng, 0, am);
            int since = eng.Log.Count;
            var r = ActivatedAbilityTests.Act(eng, 0, me, act.Index);
            if (!r.Ok) throw new Exception($"activation #{act.Index}: " + r.Rejection?.Reason);
            AnswerManaChoices(eng, act, since);
            bool mana = act.Effects.Any(e => e.Effect == CardEffect.AddMana); // 605.3a: no stack; AnswerManaChoices checked the mana
            TestHelpers.ResolveAll(eng);
            if (!mana && !eng.Log.Skip(since).OfType<SpellResolvedEvent>().Any()) throw new Exception($"activated ability #{act.Index} never resolved");
            Validate(eng);
        }
        if (acts.Count > 0) parts.Add($"{acts.Count} activated abilit{(acts.Count == 1 ? "y" : "ies")} resolved");
        return "smoke scenario completed (cast front, transform); state valid; " + string.Join("; ", parts);
    }

    /// <summary>0.3.91 (602.2, 113.6): an artifact's ability that works from its owner's hand, used there once on a permanent of each common type.</summary>
    private static string SmokeFromHand(CardDatabase db, CardDefinition def, ActivatedDef act)
    {
        var with = new CardDatabase(DslLoader.LoadFromJson(CheckModes.Helpers).All.Concat(db.All).Prepend(CheckModes.FuzzPlateau).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()));
        var eng = WardTests.BoardOn(with, 2102, new[] { 1, 1 }, new[] { (1, "cm_rock"), (1, "cm_shrine"), (1, "cm_bear") }, new[] { def.Id });
        int me = WardTests.Put(eng, 0, def.Id, Zone.Hand);
        foreach (var c in new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green, ManaColor.Colorless }) eng.TestFact(new ManaAddedEvent(0, 0, c, 6));
        WardTests.PassTo(eng, 0);
        var options = DescribedBoard.Start(eng, "activated", me, act.Index, out string? no);
        if (no != null) throw new Exception("activation from hand: " + no);
        if (options is { Length: > 0 } o) DescribedBoard.Choose(eng, o[0].Id);
        DescribedBoard.Pay(eng); DescribedBoard.Resolve(eng);
        if (eng.Log.OfType<SpellResolvedEvent>().LastOrDefault() is not { Outcome: SpellOutcome.AbilityEffects }) throw new Exception("the ability used from hand never resolved");
        Validate(eng);
        return "; its ability used from hand";
    }

    /// <summary>H1 (0.3.15, walkthrough 2026-11-27 §5): activate each of the land's mana abilities by `AbilityIndex` (untapping by
    /// passing to the next turn) and require one mana of that color. A land whose derived types include a basic land type but
    /// which offers no mana action fails: that is the pre-H bug's signature.</summary>
    private static string ManaCheck(GameEngine eng, CardDefinition def, int me)
    {
        var abilities = EffectHooks.EffectiveManaAbilities(eng.State.Objects[me], eng.State, eng.Cards);
        var (_, subs) = EffectHooks.DerivedTypes(eng.State.Objects[me], eng.State, eng.Cards);
        if (abilities.Count == 0)
        {
            if (subs.Any(EffectHooks.IsBasicLandType))
                throw new Exception($"no mana action: {def.Name} has basic land type(s) {string.Join(" ", subs.Where(EffectHooks.IsBasicLandType))} (305.6)");
            return "";
        }
        var letters = new List<string>();
        // 0.3.33 (ruling 5d9d7e3, 302.6): a land that is a creature (Dryad Arbor) can't tap the turn it entered: not offered now.
        if (EffectHooks.IsCreatureDerived(eng.State.Objects[me], eng.State, eng.Cards))
        {
            if (eng.Pending is PriorityActionRequest ps && ps.Available.Any(a => a.Type == PriorityActionType.ActivateManaAbility && a.CardObjectId == me))
                throw new Exception($"302.6: {def.Name} is a creature that entered this turn, yet its mana ability is offered");
            letters.Add("302.6 sick on entry");
            ActivatedAbilityTests.NextMain(eng, 0);
        }
        for (int i = 0; i < abilities.Count; i++)
        {
            if (eng.State.Objects[me].Tapped || !(eng.Pending is PriorityActionRequest p0 && p0.PlayerIndex == 0 && p0.Step is TurnStep.Main1 or TurnStep.Main2))
                ActivatedAbilityTests.NextMain(eng, 0);
            if (eng.Pending is not PriorityActionRequest pr || pr.PlayerIndex != 0) throw new Exception("mana: no priority for the land's controller");
            if (!pr.Available.Any(a => a.Type == PriorityActionType.ActivateManaAbility && a.CardObjectId == me && a.AbilityIndex == i))
                throw new Exception($"no mana action #{i} offered for {def.Name}");
            int before = eng.Log.OfType<ManaAddedEvent>().Count();
            var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, 0, PriorityActionType.ActivateManaAbility, me, i));
            if (!r.Ok) throw new Exception($"mana ability #{i}: " + r.Rejection?.Reason);
            var added = eng.Log.OfType<ManaAddedEvent>().Skip(before).ToList();
            if (added.Count != 1 || added[0].Color != abilities[i].Color || added[0].Amount != 1)
                throw new Exception($"mana ability #{i} did not add exactly one {abilities[i].Color}");
            Validate(eng);
            letters.Add("{" + abilities[i].Color switch { ManaColor.White => "W", ManaColor.Blue => "U", ManaColor.Black => "B", ManaColor.Red => "R", ManaColor.Green => "G", _ => "C" } + "}");
        }
        return "; mana: " + string.Join(", ", letters.Where(l => l.StartsWith("{"))) + (letters.Contains("302.6 sick on entry") ? "; 302.6: not offered the turn it entered" : "");
    }

    /// <summary>TEST-ONLY ablation (ruling 19f32e5 D0.1): skip the entry check on non-creature permanents (the pre-D0 gap).</summary>
    internal static bool TestSkipEntryCheckOnNonCreatures { get; set; }

    /// <summary>D0 (ruling 19f32e5): the entry check for any permanent that is not a creature (lands, artifacts, enchantments);
    /// creatures get it through ValidateReplacements. Empty when the card has no entry replacements.</summary>
    private static string EntryCheck(GameEngine eng, CardDefinition def, int sourceId)
    {
        if (TestSkipEntryCheckOnNonCreatures) return "";
        var entries = (def.Replacements ?? new List<ReplacementDef>()).Where(r => r.ReplacesEvent == DslVocabulary.EntryEvent).ToList();
        return ValidateEntryReplacements(eng, def, sourceId, entries);
    }

    /// <summary>AE (0.3.5) artifact driver: cast it; an Equipment equips a grizzly (an AttachedEvent "equip" must follow);
    /// any other first activated ability is activated once and resolved. ValidateState throughout.</summary>
    /// <summary>G2: a colorless creature from the stage set ({2}), payable from any basic.</summary>
    internal const string EquipHelper = "fleeing_scout";
    /// <summary>0.3.42 (§11) test ablation: no activateIf gate helper and no not-applicable verdict (Mox Jasper fails again).</summary>
    internal static bool TestActivateGateAblation;
    /// <summary>0.3.45 (E5b) ablations of the three checker fixes for C4's held-back cards: Defender = the self-combat probe
    /// attacks with a defender again (Opal-Eye); AmountAtLeast = no big-hit probe for a dealsDamage watcher (Dragonborn
    /// Champion); AddDamage = no addDamage smoke probe (Torbran).</summary>
    internal enum B5CheckerAblation { None, Defender, AmountAtLeast, AddDamage }
    internal static B5CheckerAblation TestB5CheckerAblation;

    private static string SmokeArtifact(CardDatabase db, CardDefinition def)
    {
        // G2 (compiler finding O-9): the equip target is a colorless helper (Fleeing Scout, {2}), so the stocked lands (chosen by the
        // card's own colors) always pay for it; the verdict no longer depends on the card's colors.
        // 0.3.37 (A1, 702.6c): a card with an equip quality gets a synthesized host that meets every quality (CheckCardHelpers), named
        // as a commander when a quality asks for one; every equip ability is activated on it, whatever their order on the card.
        var acts = def.Activated ?? new List<ActivatedDef>();
        bool quality = CheckCardHelpers.EquipQualities(def).Count > 0;
        string helper = quality ? CheckCardHelpers.HostId(def) : EquipHelper;
        bool cz = quality && CheckCardHelpers.HostIsCommander(def);
        string? copyHelper = CheckCardHelpers.CopySelector(def) != null ? CheckCardHelpers.CopyId(def) : null; // 0.3.38 (D71)
        // 0.3.42 (§11, Mox Jasper): an activateIf controls gate gets its helper in the deck (a synthesized creature or a basic).
        if (acts.Any(a => StackCopies.IsWord(a.Primary.TargetType))) return StackSmoke(db, def, acts.First(a => StackCopies.IsWord(a.Primary.TargetType)).Index); // D116
        var gates = acts.Select(a => (a, sel: CheckCardHelpers.ActivateGateSelector(a))).Where(x => x.sel != null && TestActivateGateAblation == false).ToList();
        var gateCards = gates.Select(x => CheckCardHelpers.BasicFor(x.sel!.Value) ?? CheckCardHelpers.ActivateGateId(def, x.a.Index))
            .Where(id => id.StartsWith("smoke_", StringComparison.Ordinal) ? db.TryGet(id, out _) : true).Distinct().ToList();
        var eng = NewGame(db, LandDeck(StockCost(def), 16).Concat(TestHelpers.Deck((def.Id, 4), (helper, cz ? 0 : 4), (copyHelper ?? helper, copyHelper != null ? 3 : 0)))
            .Concat(CheckCardHelpers.GraveyardCardType(def) != null ? Enumerable.Repeat(CheckCardHelpers.GraveyardCardId(def), 3) : Enumerable.Empty<string>())
            .Concat(gateCards.SelectMany(g => Enumerable.Repeat(g, 4)))
            .Concat(def.Replacements?.Any(r => r.InsteadNode == Riot.Node && r.Scope == "other") == true ? Enumerable.Repeat("grizzly", 4) : Enumerable.Empty<string>()).ToList(), 2101, // D106: a creature that gets riot
            cz ? null : CommandersFor(def), commandZoneCommander: cz ? helper : null);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        if (copyHelper != null) SetupPaid(eng, 0, copyHelper); // something to copy as it enters (707.5)
        int me = SetupPaid(eng, 0, def.Id);
        if (!eng.State.Battlefield.Contains(me)) throw new Exception("artifact did not enter");
        Validate(eng);
        string entry = EntryCheck(eng, def, me); // D0: the same entry check as creatures
        if (acts.Count == 0 || CheckStatTarget.Applies(acts[0]) || !def.IsPlaneswalker && (CheckDescribed.Applies(acts[0]) || CheckComposed.Applies(acts[0]))) return "smoke scenario completed (cast); state valid" + entry + SmokeChapters(eng, def, me); // 0.3.90: that ability has a stage of its own
        var equips = acts.Where(a => a.Effects.Count > 0 && a.Effects[0].Effect == CardEffect.Attach).Select(a => a.Index).ToList();
        bool equip = acts[0].Effects.Count > 0 && acts[0].Effects[0].Effect == CardEffect.Attach;
        // 0.3.37 (A1): a targeted non-equip ability ("{2}, {T}: tap target creature") gets a creature to target.
        bool creatureTarget = !equip && (def.IsPlaneswalker ? acts : acts.Take(1)).Any(a => a.TargetsRequired > 0 && a.Primary.TargetType is "creature" or "any");
        int bear = cz && equip ? SetupCommanderFromCommandZone(eng, helper) : equip || creatureTarget ? TestHelpers.SetupCreature(eng, 0, helper) : -1;
        if (acts[0].Costs.SacrificeSelector?.Contains("\"Creature\"", StringComparison.Ordinal) == true) TestHelpers.SetupCreature(eng, 0, helper); // 118.3: something to sacrifice for its cost
        if (acts[0].Zone == "hand") return "smoke scenario completed (cast); state valid" + entry + SmokeFromHand(db, def, acts[0]); // 0.3.91: Steel Wrecking Ball
        var order = equip ? equips : def.IsPlaneswalker ? acts.Where(a => !CheckDescribed.Applies(a) && !CheckComposed.Applies(a)).Select(a => a.Index).ToList() : new List<int> { 0 };
        var metGates = new HashSet<int>();
        foreach (var g in gates.Where(x => order.Contains(x.a.Index)))
        {
            if (CheckCardHelpers.BasicFor(g.sel!.Value) is string basic && gateCards.Contains(basic)) { PlayBasic(eng, basic); metGates.Add(g.a.Index); }
            else if (gateCards.Contains(CheckCardHelpers.ActivateGateId(def, g.a.Index))) { SetupNamed(eng, db, 0, CheckCardHelpers.ActivateGateId(def, g.a.Index)); metGates.Add(g.a.Index); }
        }
        if (CheckCardHelpers.GraveyardCardType(def) != null)
        { // 0.3.52 (E6c): a card of the target's type in my graveyard, so the return has a legal target (115.1, 602.2b)
            TestHelpers.GoToMainFor(eng, 0);
            TestHelpers.DrawUntilHas(eng, 0, CheckCardHelpers.GraveyardCardId(def), 1);
            eng.TestMoveObject(TestHelpers.HandCardOf(eng, 0, CheckCardHelpers.GraveyardCardId(def)), Zone.Graveyard);
        }
        foreach (int idx in order)
        {
            ActivatedAbilityTests.NextMain(eng, 0);
            if (acts[idx].Costs.Mana is { IsZero: false } am) EnsureMana(eng, 0, am); // ruling 8e30398: ramp to the ability's own cost, colours included
            else ActivatedAbilityTests.Mana(eng, 0);
            if (acts[idx].Costs.RemoveXKind is { } rxk) { if (rxk == "p1p1") eng.TestSetCounters(me, 2); else eng.TestSetCounters(me, 2, rxk); } // D102: two counters, so X = 2
            if (acts[idx].Costs.RemoveNamed is { } rnc) eng.TestSetCounters(me, rnc.Count, rnc.Name); // batch 7b: the counters its cost removes (602.2b)
            if (acts[idx].Costs.Loyalty is int loyalty) eng.TestSetCounters(me, Math.Max(0, -loyalty) + 1, Planeswalkers.Counter); // D107: enough to pay, and one left
            if (bear >= 0 && acts[idx].Primary.TargetQuality?.Contains("\"tapped\"", StringComparison.Ordinal) == true) eng.TestFact(new ObjectTappedEvent(0, bear, true)); // D108: "target tapped creature"
            // 0.3.91 (702.18a): what it was attached to has shroud now (Neurok Stealthsuit), so the next ability gets another creature
            if (equip && idx != order[0] && EffectHooks.HasKeyword(eng.State.Objects[bear], Keywords.Shroud, eng.State, eng.Cards)) { bear = TestHelpers.SetupCreature(eng, 0, helper); if (acts[idx].Costs.Mana is { IsZero: false } again) EnsureMana(eng, 0, again); }
            int since = eng.Log.Count;
            var r = ActivatedAbilityTests.Act(eng, 0, me, idx, target: bear >= 0 && (!def.IsPlaneswalker || acts[idx].TargetsRequired > 0) ? bear : null);
            // 0.3.42 (§11): an activateIf no helper can meet (a step, an opponents' count) is not applicable to the smoke; a met one must pass.
            if (!r.Ok && acts[idx].IfCondV06 != null && !metGates.Contains(idx) && TestActivateGateAblation == false
                && (r.Rejection?.Reason ?? "").EndsWith("activation condition not met (602.5).", StringComparison.Ordinal))
                return "smoke scenario completed (cast; activation not applicable: its activateIf condition can't be met here); state valid" + entry;
            if (!r.Ok) throw new Exception((equips.Count > 1 ? $"equip ability {idx}: " : "") + "activation: " + r.Rejection?.Reason);
            if (acts[idx].Costs.Loyalty != null) TestHelpers.ResolveAll(eng); // D107: 605.1a: it uses the stack even when it adds mana
            AnswerManaChoices(eng, acts[idx], since);
            TestHelpers.ResolveAll(eng);
            if (equip && !eng.Log.OfType<AttachedEvent>().Any(a => a.AttachmentId == me && a.NewHost?.Id == bear))
                throw new Exception("equip resolved without attaching");
            Validate(eng);
        }
        string what = def.IsPlaneswalker ? $"smoke scenario completed (cast, {order.Count} loyalty abilities); state valid" : !equip ? "smoke scenario completed (cast, activate); state valid"
            : equips.Count > 1 ? $"smoke scenario completed (cast, equip x{equips.Count}); state valid" : "smoke scenario completed (cast, equip); state valid";
        return what + entry + SmokeChapters(eng, def, me);
    }

    /// <summary>0.3.38 (K5, ruling 41a321a-double-strike): a mana ability that adds one mana of a chosen colour resolves at once
    /// (605.3a) and asks its colour (ManaChoiceRequest). The smoke answers it (the first option) and then checks that the mana was
    /// added. Before, the request was left open: with no trigger it went unnoticed (Lotus Petal, Manalith and Celestial Prism passed
    /// without the mana being made), and with a trigger from the sacrifice cost (Chromatic Star) ResolveAll met it and stopped.</summary>
    internal static bool TestSkipManaChoiceAnswer; // ablation: leave the colour choice open (the 0.3.37 behaviour)

    internal static void AnswerManaChoices(GameEngine eng, ActivatedDef act, int since)
    {
        if (TestSkipManaChoiceAnswer) { if (eng.Pending is ManaChoiceRequest && eng.State.QueuedTriggers.IsEmpty && eng.State.Stack.IsEmpty) goto check; return; }
        // 0.3.91 (Chromatic Sphere): mana beside another effect is no mana ability here; it is made as the stack resolves.
        for (int i = 0; i < 12 && act.Effects.Any(e => e.Effect == CardEffect.AddMana) && !eng.State.Stack.IsEmpty && eng.Pending is PriorityActionRequest p; i++)
            if (!eng.SubmitDecision(new PriorityActionResponse(p.RequestId, p.PlayerIndex, PriorityActionType.Pass)).Ok) break;
        for (int guard = 0; guard < 8 && eng.Pending is ManaChoiceRequest mc; guard++)
        {
            var rr = eng.SubmitDecision(new ManaChoiceResponse(mc.RequestId, mc.PlayerIndex, 0));
            if (!rr.Ok) throw new Exception("mana colour choice rejected: " + rr.Rejection?.Reason);
        }
        if (eng.Pending is ChooseManaMixRequest mx && eng.SubmitDecision(ManaMixTests.AnyMix(mx, new Random(1))) is { Ok: false } bad) throw new Exception("mana mix rejected: " + bad.Rejection?.Reason); // D102
        if (eng.Pending is ManaChoiceRequest or ChooseManaMixRequest) throw new Exception("mana colour choice still open after eight answers");
        check:
        // An ability that adds mana of the commander's identity, or of a colour some permanent could produce, adds nothing when there
        // is no such colour (903.4f, 106.7): the smoke expects mana only where a colour exists (Arcane Signet with no commander).
        bool addsMana = act.Effects.Any(e => e.Effect is CardEffect.AddMana
            && !(e.FromCommanderIdentity && EffectHooks.CommanderIdentity(0, eng.State, eng.Cards) is not { IsEmpty: false }));
        if (addsMana && !eng.Log.Skip(since).OfType<ManaAddedEvent>().Any())
            throw new Exception("mana ability resolved without adding mana");
    }

    /// <summary>0.3.41 (F4): the permanents a self trigger's intervening-if `controls` names (TriggerDef.IfControls), distinct, in order.</summary>
    internal static List<string> IfControlsNeeds(CardDefinition def)
        => (def.Triggers ?? Enumerable.Empty<TriggerDef>()).Select(t => t.IfControls).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    /// <summary>TEST-ONLY (0.3.41): 1 = the 0.3.40 smoke deck (no intervening-if permanent stocked); Loyal Squire fails again.</summary>
    internal static int TestF4Ablation;

    /// <summary>TEST-ONLY (0.3.42, walkthrough §5): the 0.3.41 main basic (hybrid pips ignored); Sun-Spider fails again.</summary>
    internal static bool TestSunSpiderOldLand;

    /// <summary>TEST-ONLY (0.3.52, E6c) ablations of the four checker fixes: 1 = no target helper, 2 = the draw count ignores the list's later
    /// effects, 4 = no second creature for an enter-return, 8 = no graveyard card for an activated return.</summary>
    internal static int TestE6cAblation;
    /// <summary>TEST-ONLY (0.3.53, E7a) ablations: F1 = no helper creature beside a static; F3 = the copy is judged as if no selector matched it (0.3.52).</summary>
    internal static bool TestF1Ablation = false, TestF3Ablation = false;
    /// <summary>0.3.53 (F3): a nonlegendary creature with a subtype its own static affects; the plain creature that must stay unaffected.</summary>
    private static bool AffectsItsOwnCopy(CardDefinition def)
        => !def.IsLegendary && CheckCardHelpers.AffectedSubtypes(def) is { Count: > 0 } subs && def.Subtypes?.Any(x => subs.Contains(x, StringComparer.OrdinalIgnoreCase)) == true;
    private static string OutsiderFor(CardDefinition def) => CheckCardHelpers.AffectedSubtypes(def)!.Contains("Bear", StringComparer.OrdinalIgnoreCase) ? EquipHelper : "grizzly";
    /// <summary>0.3.52 (E6c): an enters-the-battlefield trigger of the card itself whose effect returns a permanent to a hand ("return a
    /// creature you control", 400.7): with no other creature the probe is the only choice and returns itself.</summary>
    private static bool ReturnsAnotherCreature(CardDefinition def)
        => (TestE6cAblation & 4) == 0 && def.Types?.Contains("Creature") == true && (def.Triggers ?? new List<TriggerDef>()).Any(t => t.Source == null && t.On(TriggerEvent.EntersBattlefield)
            && (t.Effect == CardEffect.MoveZoneTo || t.Pump?.List is { } l && l.Any(x => x.Effect == CardEffect.MoveZoneTo)));

    private static GameEngine FreshMine(CardDatabase db, CardDefinition def, ulong seed)
    {
        // 0.3.42 (§5, compiler finding): the main basic from the stockable cost, so a hybrid pip ({W/U}) picks a colour it can pay.
        string land = TestSunSpiderOldLand ? LandFor(def.Cost) : LandFor(Stockable(def.Cost));
        var deck = new List<string>();
        var statics = def.Statics ?? Enumerable.Empty<StaticDef>().ToList();
        var need = statics.Where(s => s.Duration == "asLongAs" && s.WhileControlsDef != null)
            .Select(s => s.WhileControlsDef!).ToList();
        need.AddRange((def.Replacements ?? Enumerable.Empty<ReplacementDef>())
            .Where(r => r.Duration == "asLongAs" && r.WhileControlsDef != null)
            .Select(r => r.WhileControlsDef!).Where(id => !need.Contains(id)));
        // 0.3.37 (A2): the synthesized helpers that meet v0.25 controls-selector gates (CheckCardHelpers).
        // 0.3.38 (§7.1, R-5): a basic-land gate of a colour the deck does not stock (Sejiri Merfolk: blue, gated on a Plains) stocks that basic.
        { int gi = 0; string other0 = land == "forest" ? "plains" : "forest";
          if (CheckCardHelpers.CopySelector(def) != null) need.Add(CheckCardHelpers.CopyId(def)); // 0.3.38 (D71): a permanent to copy
          foreach (var (_, sel) in CheckCardHelpers.GateSelectors(def))
          {
              var b = CheckCardHelpers.BasicFor(sel);
              if (b == null) { need.Add(CheckCardHelpers.GateId(def, gi)); if (def.Statics?.Any(x => x.WhileCond?.Contains("\"atLeast\"", StringComparison.Ordinal) == true) == true) need.Add(CheckCardHelpers.GateId(def, gi)); } // E9a row 3: four copies
              else if (TestB3GateBasicAblation == B3CheckerAblation.None && !LandDeck(def.Cost, 20).Contains(b, StringComparer.OrdinalIgnoreCase) && b != other0 && !need.Contains(b)) need.Add(b);
              gi++;
          } }
        if (CheckCardHelpers.NeedsStory(def)) need.Add(CheckCardHelpers.StoryId); // E8a: two artifacts
        if (statics.Count > 0 || CheckCardHelpers.NeedsStory(def) || (def.Replacements ?? Enumerable.Empty<ReplacementDef>().ToList()).Count > 0)
        {
            // Duration/static/replacement cards stock the complement basic (colored
            // buddies) plus any named while-permanent the gate needs (castable via
            // SetupCreature). Replacement cards also stock victim bears for the
            // live death/damage probes (live + post-expiry/gate re-probe + gate
            // permanent when it is a bear).
            string other = land == "forest" ? "plains" : "forest";
            int lands = 16 - 2 * need.Count;
            int bears = (def.Replacements ?? Enumerable.Empty<ReplacementDef>().ToList()).Count > 0 ? 3 : (def.IsLegendary || statics.Any(s => s.Zone == "graveyard")) && statics.Count > 0 ? 2 : 0; // 0.3.31: a legendary card's buddy; 0.3.37: a graveyard static's
            deck.AddRange(LandDeck(def.Cost, lands - bears)); deck.AddRange(TestHelpers.Deck((other, 4), (def.Id, 4)));
            if (bears > 0) deck.AddRange(TestHelpers.Deck(("grizzly", bears)));
            if (CheckCardHelpers.AffectedSubtypes(def) != null) deck.AddRange(TestHelpers.Deck((CheckCardHelpers.AffectedId(def), 2))); // 0.3.42 (§8)
            foreach (var id in need) deck.AddRange(TestHelpers.Deck((id, 2)));
            if (CheckCardHelpers.NeedsStory(def) && statics.Count > 0) deck.AddRange(TestHelpers.Deck(("grizzly", 2))); // E10: the creature beside it while the gate is closed (OpenStory)
        }
        else if (TestF4Ablation == 0 && IfControlsNeeds(def) is { Count: > 0 } trig)
        {
            // 0.3.41 (F4, review bb8ae06 Q1): a trigger's intervening-if `controls` permanent (Loyal Squire: a Grizzly Bears) is stocked,
            // two of it with the complement basic, as a while-permanent is above; the smoke casts it before the trigger (603.4).
            string other = land == "forest" ? "plains" : "forest";
            deck.AddRange(LandDeck(def.Cost, 16 - 2 * trig.Count)); deck.AddRange(TestHelpers.Deck((other, 4), (def.Id, 4)));
            foreach (var id in trig) deck.AddRange(TestHelpers.Deck((id, 2)));
        }
        else if (ReturnsAnotherCreature(def))
        { // 0.3.52 (E6c): "return a creature you control to its owner's hand" on enter: a second creature to choose, or the probe returns itself (Whitemane Lion)
            deck.AddRange(LandDeck(def.Cost, 16)); deck.AddRange(TestHelpers.Deck((def.Id, 4), (EquipHelper, 4)));
        }
        else { deck.AddRange(LandDeck(def.Cost, 20)); deck.AddRange(TestHelpers.Deck((def.Id, 4))); }
        if (AffectsItsOwnCopy(def)) deck.AddRange(TestHelpers.Deck((OutsiderFor(def), 2))); // 0.3.53 (F3)
        // 0.3.53 (E7a, F1 of review e6dc897): the first two branches (a static, an intervening-if) need the helper creature too (Keymaster Rogue).
        if (!TestF1Ablation && ReturnsAnotherCreature(def) && !deck.Contains(EquipHelper)) deck.AddRange(TestHelpers.Deck((EquipHelper, 4)));
        // 0.3.37 (B1, Nagao): two combats after its own attack: both decks are longer so nobody is decked first.
        var selfT0 = (def.Triggers ?? Enumerable.Empty<TriggerDef>()).Where(t => t.Source == null).ToList();
        bool bothCombats = selfT0.Any(t => t.On(TriggerEvent.Blocks)) && selfT0.Any(t => t.On(TriggerEvent.BecomesBlocked) || t.On(TriggerEvent.IsDealtDamage));
        if (bothCombats) deck.AddRange(LandDeck(def.Cost, 12));
        // 0.3.28: a flier whose own trigger needs it blocked (becomes blocked, is dealt damage) meets a reach blocker.
        bool flierBlocked = def.Keywords != null && def.Keywords.Contains(Keywords.Flying)
            && (def.Triggers ?? Enumerable.Empty<TriggerDef>()).Any(t => t.Source == null && (t.On(TriggerEvent.BecomesBlocked) || t.On(TriggerEvent.IsDealtDamage)));
        var opp = flierBlocked ? OppDeck.Concat(TestHelpers.Deck(("giant_spider", 3))).ToList() : null;
        // 0.3.37 (A2): a gate the smoke closes by Murdering its helper needs a longer opposing deck with more Murders.
        if (CheckCardHelpers.GateSelectors(def).Count > 0) opp = (opp ?? OppDeck).Concat(TestHelpers.Deck(("swamp", 10), ("murder", def.Statics?.Any(x => x.WhileCond?.Contains("\"atLeast\"", StringComparison.Ordinal) == true) == true ? 8 : 3))).ToList();
        // 0.3.37 (B1, Nagao): a card that both blocks and is blocked (bushido) meets two grizzlies in two combats, after its own
        // attack: the opposing deck is longer, with more grizzlies, so it isn't decked before the second combat.
        if (bothCombats)
            opp = (opp ?? OppDeck).Concat(TestHelpers.Deck(("swamp", 10), ("grizzly", 3))).ToList();
        // 0.3.38 (§7.1, K3): a self becomesTarget trigger: a harmless targeting instant (CheckCardHelpers.NudgeId) in the deck of
        // the player whose spell it watches (the opponent unless its `by` says you).
        if (CheckCardHelpers.NudgedBy(def) is int nb)
        {
            if (nb == 1) opp = (opp ?? OppDeck).Concat(TestHelpers.Deck((CheckCardHelpers.NudgeId, 3))).ToList();
            else deck.AddRange(TestHelpers.Deck((CheckCardHelpers.NudgeId, 3)));
        }
        var eng = NewGame(db, deck, seed, CommandersFor(def), opp);
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        return eng;
    }

    /// <summary>Clone driver (creature kind, CopyPermanent effect): the opponent
    /// fields a grizzly model, the clone is cast targeting it, and it must
    /// enter as a copy (printed P/T of the model, EnterBattlefield outcome).</summary>
    private static string SmokeCloneCreature(CardDatabase db, CardDefinition def, string? expectRaw)
    {
        var eng = FreshMine(db, def, 2001);
        int model = TestHelpers.SetupCreature(eng, 1, "grizzly");
        TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
        TestHelpers.GoToMainFor(eng, 0);
        EnsureMana(eng, 0, Total(eng, 0, def));
        int hid = TestHelpers.HandCardOf(eng, 0, def.Id);
        if (hid < 0) throw new Exception("never drew " + def.Id);
        int mark = eng.Log.Count;
        TestHelpers.Cast(eng, 0, hid, model);
        TestHelpers.ResolveAll(eng);
        var entered = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
            .FirstOrDefault(m => m.FromZone == Zone.Stack && m.NewObject.Zone == Zone.Battlefield
                && m.NewObject.DefinitionId == def.Id);
        if (entered == null) throw new Exception("clone never entered the battlefield");
        var copy = eng.Log.Skip(mark).OfType<CopiedEvent>()
            .FirstOrDefault(c => c.Entry.ObjectId == entered.NewObject.Id);
        if (copy == null) throw new Exception("no CopiedEvent for the clone");
        if (!copy.Entry.CopiedDefId.Equals("grizzly", StringComparison.OrdinalIgnoreCase))
            throw new Exception($"clone copied {copy.Entry.CopiedDefId}, not the grizzly");
        var eo = eng.State.Objects[entered.NewObject.Id];
        var modelDef = db.Get("grizzly");
        if (EffectHooks.FullPower(eo, eng.State, db) != modelDef.Power
            || EffectHooks.FullToughness(eo, eng.State, db) != modelDef.Toughness)
            throw new Exception("clone P/T != model printed P/T");
        if (!eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.EnterBattlefield))
            throw new Exception("no EnterBattlefield resolution in log");
        Validate(eng);
        return "smoke scenario completed; state valid" + EvaluateTriggerExpect(eng, def, expectRaw);
    }

    private static string SmokeCreature(CardDatabase db, CardDefinition def, string? expectRaw)
    {
        // Clone shape: a creature with a cast-time copy effect. It needs a model
        // on the board first, so it gets its own driver (the generic one would
        // try to cast it with no legal target).
        if (def.Effect == CardEffect.CopyPermanent)
            return SmokeCloneCreature(db, def, expectRaw);
        var eng = FreshMine(db, def, 2001);
        // Satisfy intervening-if clauses first (data-driven: any permanent the card asks for).
        foreach (var t in def.Triggers ?? Enumerable.Empty<TriggerDef>())
        {
            if (t.IfControls != null
                && !eng.State.Battlefield.Any(id => eng.State.Objects[id].DefinitionId == t.IfControls
                    && eng.State.Objects[id].ControllerIndex == 0))
            {
                if (TestF4Ablation == 0) SetupNamed(eng, db, 0, t.IfControls); // 0.3.41 (F4): pays its colours (EnsureMana)
                else TestHelpers.SetupCreature(eng, 0, t.IfControls);
            }
        }
        if (CheckCardHelpers.CopySelector(def) != null) SetupPaid(eng, 0, CheckCardHelpers.CopyId(def)); // 0.3.38 (D71): something to copy
        if (ReturnsAnotherCreature(def)) SetupPaid(eng, 0, EquipHelper); // 0.3.52 (E6c): the creature the enter trigger returns, not the probe
        int me = SetupPaid(eng, 0, def.Id);
        if (!eng.State.Battlefield.Contains(me)) throw new Exception("creature did not enter");
        bool attacks = (def.Triggers ?? Enumerable.Empty<TriggerDef>()).Any(t => t.Source == null && (t.On(TriggerEvent.Attacks) || t.On(TriggerEvent.AttacksUnblocked) // D105: the smoke's attack isn't blocked
            || (t.On(TriggerEvent.BecomesTapped) && !EffectHooks.HasKeyword(eng.State.Objects[me], Keywords.Vigilance, eng.State, eng.Cards)))); // 0.3.38 (§7.1): attacking taps it
        bool needsUnblockedDamage = (def.Triggers ?? Enumerable.Empty<TriggerDef>()).Any(t => t.Source == null && t.On(TriggerEvent.DealsDamage));
        if (attacks || needsUnblockedDamage)
        {
            var dar = TestHelpers.SetupAttack(eng, 0);
            // Data-driven: only creatures the engine offers as legal attackers declare attacks
            // (e.g. a defender never attacks; it simply has no attacks trigger to satisfy).
            if (!dar.LegalAttackers.Any(o => o.CreatureId == me))
            {
                if (attacks || needsUnblockedDamage)
                    throw new Exception("creature has an attack/damage trigger but cannot attack");
            }
            else
            {
                var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, 0,
                    ImmutableArray.Create(new AttackAssignment(me, 1))));
                if (!r.Ok) throw new Exception("attack declaration: " + r.Rejection?.Reason);
                TestHelpers.FinishCombat(eng);
                TestHelpers.ResolveAll(eng);
            }
        }
        // 0.3.91 (702.20b): a creature with vigilance doesn't tap as it attacks, so its "becomes tapped" comes from a plain tap (Wylie Duke, Atiin Hero).
        if (!attacks && eng.State.Battlefield.Contains(me) && (def.Triggers ?? Enumerable.Empty<TriggerDef>()).Any(t => t.Source == null && t.On(TriggerEvent.BecomesTapped)))
        { eng.TestFact(new ObjectTappedEvent(0, me, true)); WardTests.PassTo(eng, 0); TestHelpers.ResolveAll(eng); }
        // 0.3.26 (ruling 684f7ce): blocks / becomes blocked / is dealt damage. This creature attacks and an opponent's grizzly blocks
        // it (becomes blocked, is dealt damage); then a grizzly attacks and this creature blocks it (blocks, is dealt damage).
        var selfTrs = (def.Triggers ?? Enumerable.Empty<TriggerDef>()).Where(t => t.Source == null).ToList();
        bool blockedOrHurt = selfTrs.Any(t => t.On(TriggerEvent.BecomesBlocked) || t.On(TriggerEvent.IsDealtDamage));
        bool blocks = selfTrs.Any(t => t.On(TriggerEvent.Blocks));
        // 0.3.45 (C4 review, Opal-Eye): a defender never attacks (702.3b); when the same trigger also fires on blocks (bushido's
        // blocks-or-becomes-blocked), the blocking combat below places it, so the attacking combat is skipped, not forced.
        bool cantAttack = TestB5CheckerAblation != B5CheckerAblation.Defender && eng.State.Objects.TryGetValue(me, out var meObj)
            && eng.State.Battlefield.Contains(me) && EffectHooks.HasKeyword(meObj, Keywords.Defender, eng.State, eng.Cards); // the probe may be gone (a sacrificed token)
        if (blockedOrHurt && cantAttack && !blocks) throw new Exception("creature has a becomes-blocked/damage trigger but cannot attack");
        if (blockedOrHurt && !cantAttack && eng.State.Battlefield.Contains(me)) BlockedCombat(eng, me, attackerIsMine: true);
        if (blocks && eng.State.Battlefield.Contains(me)) me = BlockedCombat(eng, me, attackerIsMine: false);
        if ((def.Triggers ?? Enumerable.Empty<TriggerDef>()).Any(t => t.Event is TriggerEvent.Upkeep or TriggerEvent.EndStep or TriggerEvent.Draw or TriggerEvent.FirstMainPhase or TriggerEvent.BeginningOfCombat)) // G1: FirstMainPhase
        {
            int t0 = eng.State.TurnNumber;
            TestHelpers.PassUntil(eng, e => e.State.TurnNumber >= t0 + 2 && e.State.Step == TurnStep.Main1
                && e.Pending is PriorityActionRequest, 1200);
            TestHelpers.ResolveAll(eng);
        }
        // 0.3.38 (§7.1, K3): "whenever this becomes the target of a spell": the watched player casts the nudge at it.
        if (CheckCardHelpers.NudgedBy(def) is int caster && eng.State.Battlefield.Contains(me))
        {
            TestHelpers.DrawUntilHas(eng, caster, CheckCardHelpers.NudgeId, 1);
            EnsureMana(eng, caster, ManaCost.Parse("{1}"));
            int n = TestHelpers.HandCardOf(eng, caster, CheckCardHelpers.NudgeId);
            if (n < 0) throw new Exception("never drew the targeting helper");
            TestHelpers.Cast(eng, caster, n, me);
            TestHelpers.ResolveAll(eng);
        }
        // 0.3.30 (706): "whenever you roll one or more dice" — the smoke game has its controller roll one d6 (a roll instruction as an
        // ability would make it; the roll itself is pinned by DiceTests).
        // E8b (119.9): "whenever you gain life": the smoke game's controller gains 1 life.
        if ((def.Triggers ?? Enumerable.Empty<TriggerDef>()).Any(t => t.Source == null && t.Event == TriggerEvent.GainsLife) && eng.State.Battlefield.Contains(me))
        {
            eng.TestSetLife(0, eng.State.Players[0].Life + 1);
            TestHelpers.ResolveAll(eng);
        }
        if ((def.Triggers ?? Enumerable.Empty<TriggerDef>()).Any(t => t.Source == null && t.Event == TriggerEvent.RollsDice) && eng.State.Battlefield.Contains(me))
        {
            eng.TestRollDice(0, 6, 1);
            TestHelpers.ResolveAll(eng);
        }
        if ((def.Triggers ?? Enumerable.Empty<TriggerDef>()).Any(t => t.Source == null && (t.On(TriggerEvent.Dies) || t.On(TriggerEvent.LeavesBattlefield)))
            && eng.State.Battlefield.Contains(me))
        {
            TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
            TestHelpers.GoToMainFor(eng, 1);
            EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
            int m = TestHelpers.HandCardOf(eng, 1, "murder");
            if (m < 0) throw new Exception("opponent never drew Murder");
            TestHelpers.Cast(eng, 1, m, me);
            TestHelpers.ResolveAll(eng);
            if (eng.State.Battlefield.Contains(me)) throw new Exception("creature survived Murder");
        }
        // Every non-conditional trigger (or satisfied condition) must have been placed by now.
        foreach (var t in def.Triggers ?? Enumerable.Empty<TriggerDef>())
        {
            if (t.Source != null || t.Chapter > 0) continue; // E1: watcher triggers are driven by SmokeWatchers below; D118: chapters by SmokeChapters
            if (t.DelayedUntilStep.HasValue)
            {
                if (!eng.Log.OfType<DelayedTriggerCreatedEvent>().Any(e => e.Delayed.DefinitionId == def.Id))
                    throw new Exception($"delayed trigger ({t.Event}) never created");
            }
            else if (!eng.Log.OfType<TriggerPlacedEvent>().Any(e => e.DefinitionId == def.Id) && !(t.TargetSpec != null && DroppedForNoTarget(eng, def.Id))
                     && t.Condition == null) // 0.3.37: a v0.6 intervening-if the smoke game may not meet (TriggerConditionTests pin both ways)
                throw new Exception($"trigger ({t.Event}) never placed on the stack");
        }
        string storyNote = OpenStory(eng, db, def, me); // E8a: gates closed before the enduring story, open after it
        string staticNote = storyNote + ((def.Statics != null && def.Statics.Count > 0) ? ValidateStaticPump(db, eng, def, me) + ValidateGraveyardStatics(db, eng, def, me) : "");
        string replNote = (def.Replacements != null && def.Replacements.Count > 0) ? ValidateReplacements(db, eng, def, me) : "";
        replNote += SmokeChapters(eng, def, me);
        Validate(eng);
        string watchNote = (def.Triggers ?? Enumerable.Empty<TriggerDef>()).Any(t => t.Source != null) ? SmokeWatchers(db, def) : "";
        return "smoke scenario completed; state valid" + staticNote + replNote + watchNote + EvaluateTriggerExpect(eng, def, expectRaw);
    }

    /// <summary>0.3.28: a trigger with a chosen target (603.3d) that triggered but had no legal target in the smoke game (the stage
    /// has no permanent its selector names, e.g. Frodo's Equipment) was removed as it was put on the stack: that is evidence it
    /// triggered. Its resolution is pinned by the engine's own tests (TriggeredTargetTests).</summary>
    /// <summary>0.3.91 (603.3d): how often a trigger of this card came and was removed, as this board has nothing it may target. Its event did happen; its target and its effect are
    /// then CheckDescribed's to try, so a card that stage doesn't try counts none.</summary>
    private static int Untargeted(GameEngine eng, CardDefinition def)
    {
        if (!CheckDescribed.Uses(def).Any(u => u.Place == "triggered") && !CheckComposed.Uses(def).Any(u => u.Place == "triggered")) return 0;
        var mine = eng.Log.OfType<TriggerQueuedEvent>().Where(q => q.Trigger.DefinitionId == def.Id).Select(q => q.Trigger.TriggerId).ToHashSet();
        return eng.Log.OfType<TriggerDroppedEvent>().Count(d => mine.Contains(d.TriggerId) && d.Reason.StartsWith("no legal target", StringComparison.Ordinal));
    }
    private static bool DroppedForNoTarget(GameEngine eng, string defId)
    {
        var mine = eng.Log.OfType<TriggerQueuedEvent>().Where(e => e.Trigger.DefinitionId == defId).Select(e => e.Trigger.TriggerId).ToHashSet();
        return eng.Log.OfType<TriggerDroppedEvent>().Any(d => mine.Contains(d.TriggerId) && d.Reason.Contains("603.3d", StringComparison.Ordinal));
    }

    /// <summary>D118: a Saga gets its lore counters one by one: each chapter triggers (or had no target, 603.3d) and, once the last one has left the stack, the Saga is sacrificed (704.5s).</summary>
    private static string SmokeChapters(GameEngine eng, CardDefinition def, int me)
    {
        var chapters = (def.Triggers ?? new List<TriggerDef>()).Where(t => t.Chapter > 0).Select(t => t.Chapter).OrderBy(n => n).ToList();
        if (chapters.Count == 0) return "";
        for (int n = 2; n <= chapters[^1] && eng.State.Objects.TryGetValue(me, out var o); n++)
            if (NamedCounters.CountOf(o, Sagas.Counter) < n) { eng.TestSetCounters(me, n, Sagas.Counter); TestHelpers.ResolveAll(eng); }
        var queued = eng.Log.OfType<TriggerQueuedEvent>().Where(e => e.Trigger.DefinitionId == def.Id).Select(e => e.Trigger.Chapter).ToHashSet();
        foreach (int n in chapters) if (!queued.Contains(n)) throw new Exception($"chapter {Sagas.Roman(n)} never triggered");
        if (eng.State.Battlefield.Contains(me)) throw new Exception("the Saga was not sacrificed after its last chapter");
        return $"; {chapters.Count} chapters, then sacrificed";
    }

    /// <summary>TEST-ONLY ablation (CheckCardAmountTests): the expected amount is the card's fixed EffectValue (the 0.3.26 bug).</summary>
    internal static bool TestFixedExpectedAmount { get; set; }

    /// <summary>0.3.27 (ruling 708cf4d item 1): the amount a just-cast spell's effect should apply. A fixed amount is EffectValue; a
    /// computed amount (608.2h) is read through the engine's one reader, `Amounts.Evaluate`, on the state just before the spell
    /// resolves (the spell is on top of the stack; nothing acts in between). The resolver for an object that left is not needed
    /// here (no smoke target leaves before resolution).</summary>
    private static int ExpectedAmount(GameEngine eng, CardDefinition def, int? targetObjectId)
    {
        if (def.EffectAmount is not ComputedAmount ca || TestFixedExpectedAmount) return def.EffectValue;
        var top = eng.State.Stack.LastOrDefault(s => s.DefinitionId == def.Id && s.ControllerIndex == 0)
            ?? throw new Exception("the spell is not on the stack");
        return Amounts.Evaluate(ca, new AmountContext(top.ControllerIndex, top.SourceObjectId, targetObjectId, def, _ => null), eng.State, eng.Cards);
    }

    /// <summary>0.3.26: one combat in which <paramref name="me"/> (player 0's) and an opponent's grizzly meet: player 0 attacks with
    /// `me` and the grizzly blocks it, or the grizzly attacks and `me` blocks it. A creature that can't attack or block (or can't be
    /// blocked by a grizzly) fails with a reason, like the attack driver. Returns the id of `me` afterwards (MeetInCombat).</summary>
    private static int BlockedCombat(GameEngine eng, int me, bool attackerIsMine)
    {
        // 0.3.28 (compiler finding at 1f6416d): a creature with flying is blocked only by flying or reach (702.9b, 702.17b): the
        // opponent's deck carries Giant Spiders (reach) for it (FreshMine).
        bool flier = attackerIsMine && EffectHooks.HasKeyword(eng.State.Objects[me], Keywords.Flying, eng.State, eng.Cards);
        int bear = TestHelpers.SetupCreature(eng, 1, flier ? "giant_spider" : "grizzly");
        if (!attackerIsMine) return MeetInCombat(eng, 1, bear, me, "creature has a blocks trigger but cannot block");
        MeetInCombat(eng, 0, me, bear, "creature has a becomes-blocked/is-dealt-damage trigger but cannot attack or be blocked");
        return me;
    }

    private static bool Menace(GameEngine eng, int attacker)
        => eng.State.Objects.TryGetValue(attacker, out var o) && EffectHooks.HasKeyword(o, Keywords.Menace, eng.State, eng.Cards);

    /// <summary>0.3.38 (§7.1, 702.111b): the smoke's block of <paramref name="attacker"/> by <paramref name="blocker"/>: a menace
    /// attacker is blocked by the blocker and one more legal blocker of the same player, or not at all (the smoke sets up a second
    /// creature first). Ablation OneBlocker: one blocker although a second could block: the engine refuses it. (Finding: with no
    /// second creature able to block, the engine accepts a lone blocker, D7's M1; 702.111b says it can't be blocked by one.)</summary>
    internal enum B3MenaceAblation { None, OneBlocker }
    internal static B3MenaceAblation TestB3MenaceAblation { get; set; }
    private static ImmutableArray<BlockAssignment> BlockWith(GameEngine eng, DeclareBlockersRequest dbr, int blocker, int attacker)
    {
        if (!Menace(eng, attacker) || TestB3MenaceAblation == B3MenaceAblation.OneBlocker) return ImmutableArray.Create(new BlockAssignment(blocker, attacker));
        int second = dbr.LegalBlockers.Where(b => b.CreatureId != blocker && b.CanBlockAttackerIds.Contains(attacker)).Select(b => b.CreatureId).DefaultIfEmpty(-1).First();
        return second < 0 ? ImmutableArray<BlockAssignment>.Empty : ImmutableArray.Create(new BlockAssignment(blocker, attacker), new BlockAssignment(second, attacker));
    }

    /// <summary>0.3.26: player <paramref name="attackingPlayer"/> attacks the other player with <paramref name="attacker"/>, and
    /// <paramref name="blocker"/> blocks it; combat runs to its end and the stack resolves. Returns the blocker's id, a new one if it had to come back (400.7).</summary>
    private static int MeetInCombat(GameEngine eng, int attackingPlayer, int attacker, int blocker, string why)
    {
        if (Menace(eng, attacker)) TestHelpers.SetupCreature(eng, 1 - attackingPlayer, "grizzly"); // 0.3.38 (702.111b): a second blocker
        // TestHelpers.SetupAttack, in its two steps. 0.3.83 (Battle-Mad Ronin): a creature that attacks each combat if able (508.1d) attacked on its own turn and is
        // still tapped, so it can't block (509.1a): it leaves and comes back untapped. Only an attack requirement taps the blocker here.
        int t = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber >= t + 2 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest);
        if (eng.State.Objects.TryGetValue(blocker, out var bo) && bo.Zone == Zone.Battlefield && bo.Tapped)
        {
            eng.TestMoveObject(blocker, Zone.Exile);
            blocker = eng.State.Objects.Values.Where(o => o.Zone == Zone.Exile && o.DefinitionId == bo.DefinitionId).Max(o => o.Id);
            var before = eng.State.Battlefield;
            eng.TestMoveObject(blocker, Zone.Battlefield);
            blocker = eng.State.Battlefield.Except(before).First(id => eng.State.Objects[id].DefinitionId == bo.DefinitionId);
            TestHelpers.ResolveAll(eng);
        }
        var dar = TestHelpers.PassToDeclare(eng, attackingPlayer);
        if (!dar.LegalAttackers.Any(o => o.CreatureId == attacker)) throw new Exception(why);
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, attackingPlayer,
            ImmutableArray.Create(new AttackAssignment(attacker, 1 - attackingPlayer))));
        if (!r.Ok) throw new Exception("attack declaration: " + r.Rejection?.Reason);
        bool blockedIt = false;
        TestHelpers.FinishCombat(eng, dbr =>
        {
            if (!dbr.LegalBlockers.Any(b => b.CreatureId == blocker && b.CanBlockAttackerIds.Contains(attacker))) return ImmutableArray<BlockAssignment>.Empty;
            var bl = BlockWith(eng, dbr, blocker, attacker);
            blockedIt = !bl.IsEmpty;
            return bl;
        });
        if (!blockedIt) throw new Exception(why);
        TestHelpers.ResolveAll(eng);
        return blocker;
    }

    /// <summary>E9a (Kíli, Puresteel Paladin): "whenever a [Dwarf or Equipment] enters", which no pool creature matches: two blank cards made to
    /// match its source enter one after the other in one turn. Each entry places the trigger, a `limit: oncePerTurn` one only the first
    /// time (603.2d), and a drawing trigger draws its cards each time. Null: more than one trigger, or a source asking for more than types.</summary>
    private static string? DriveEntries(CardDatabase db, CardDefinition def, List<TriggerDef> triggers)
    {
        static string First(ImmutableArray<string> all, ImmutableArray<string> any) => !all.IsDefaultOrEmpty ? all[0] : !any.IsDefaultOrEmpty ? any[0] : "";
        if (triggers.Count != 1) return null;
        var t = triggers[0];
        string sub = First(t.Source!.Subtypes, t.Source.AnySubtypes), type = First(t.Source.Types, t.Source.AnyTypes);
        if (type == "") type = SubtypeTable.Normalize(sub) == SubtypeTable.Normalize("Equipment") ? "Artifact" : "Creature";
        var sups = t.Source.Supertypes.IsDefaultOrEmpty ? Array.Empty<string>() : t.Source.Supertypes.ToArray(); // D104: "another nontoken legendary permanent"
        if (sups.Length > 0 && t.TargetSpec != null) return null; // it may have nothing to target (603.3d): Loran, Disciple of History
        var blank = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.40\",\"cards\":[{\"id\":\"check_blank\",\"oracleId\":\"check_blank\",\"name\":\"Check Blank\",\"manaCost\":\"{1}\",\"types\":[\"" + type + "\"]"
            + (sups.Length == 0 ? "" : ",\"supertypes\":[\"" + string.Join("\",\"", sups) + "\"]") + (sub == "" ? "" : ",\"subtypes\":[\"" + sub + "\"]") + (type == "Creature" ? ",\"power\":1,\"toughness\":3" : "") + "}]}").All.First();
        var view = new CharView(0, blank.Types ?? new List<string>(), (blank.Subtypes ?? new List<string>()).Select(SubtypeTable.Normalize).ToList(), sups, false);
        if (!blank.Supported || !Selectors.Matches(t.Source with { Controller = null, Other = false }, new Candidate(CandidateKind.Permanent, -1, view), new SelectorContext(-2, 0))) return null;
        var eng = NewGame(new CardDatabase(db.All.Append(blank)), LandDeck(def.Cost, 20).Concat(TestHelpers.Deck((def.Id, 4), (blank.Id, 6))).ToList(), 2005, oppDeck: t.Source.Controller == "opponent" ? OppDeck.Concat(TestHelpers.Deck((blank.Id, 6))).ToList() : null); // the entry must be the opponent's for "an opponent controls"
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        SetupPaid(eng, 0, def.Id);
        int Placed() => eng.Log.OfType<TriggerPlacedEvent>().Count(e => e.DefinitionId == def.Id) + Untargeted(eng, def);
        int Drawn() => eng.Log.OfType<CardDrawnEvent>().Count(e => e.PlayerIndex == 0);
        bool draws = t.Effect == CardEffect.DrawCards;
        for (int n = 1; n <= 2; n++)
        {
            int placed = Placed(), drawn = Drawn(), want = n == 2 && t.OncePerTurn != null ? 0 : 1;
            int card = eng.State.Objects.Values.Where(o => o.OwnerIndex == (t.Source!.Controller == "opponent" ? 1 : 0) && o.DefinitionId == blank.Id && o.Zone is Zone.Library or Zone.Hand).Select(o => o.Id).DefaultIfEmpty(-1).Min();
            if (card < 0) throw new Exception("entry driver: no blank card left");
            eng.TestMoveObject(card, Zone.Battlefield);
            TestHelpers.ResolveAll(eng);
            if (Placed() - placed != want) throw new Exception($"watcher trigger placed {Placed() - placed} times on entry {n} of a matching permanent, expected {want}");
            if (draws && Drawn() - drawn != want * t.EffectValue) throw new Exception($"watcher trigger drew {Drawn() - drawn} cards on entry {n} of a matching permanent, expected {want * t.EffectValue}");
        }
        Validate(eng);
        return $"; watcher trigger driven by a blank {(sub == "" ? type : sub)} entering twice" + (draws ? ", cards drawn counted" : "");
    }

    /// <summary>TEST-ONLY ablation (WardTests): the engine the driver builds runs with this ward ablation, so a wrong engine must fail the card.</summary>
    internal static GameEngine.WardAblation TestUnlessAblation { get; set; }

    /// <summary>0.3.60 (D94, 118.12a): "whenever an opponent casts their [Nth] [kind of] spell, draw a card unless that player pays {X}". On two of the opponent's
    /// turns they cast a blank noncreature spell the trigger's source matches (after Nth - 1 others): first they pay, then they don't. The question must be theirs, at the
    /// amount the card names; the cards are drawn only when it isn't paid; a further spell the same turn asks nothing. Null when it isn't this kind of trigger.</summary>
    private static string? DriveUnlessPaid(CardDatabase db, CardDefinition def, List<TriggerDef> triggers)
    {
        if (triggers.Count != 1) return null;
        var t = triggers[0];
        var e = t.Pump is { Effect: CardEffect.EffectList, List: { Length: 1 } one } ? one[0] : t.Pump;
        if (e?.Unless is not { } u || !t.On(TriggerEvent.CastSpell) || t.Source!.Controller == "you") return null;
        var probe = new[] { "Artifact", "Enchantment", "Creature" }.Select(type => DslLoader.LoadFromJson("{\"schemaVersion\":\"0.42\",\"cards\":[{\"id\":\"check_spell\",\"oracleId\":\"check_spell\",\"name\":\"Check Spell\",\"manaCost\":\"{0}\",\"types\":[\"" + type
                + "\"]" + (type == "Creature" ? ",\"power\":1,\"toughness\":1" : "") + "}]}").All.First())
            .FirstOrDefault(d => Selectors.Matches(t.Source with { Controller = null }, new Candidate(CandidateKind.Spell, -1, new CharView(0, d.Types!, new List<string>(), Array.Empty<string>(), false)), new SelectorContext(-2, 0)));
        if (probe == null) return null;
        var eng = NewGame(new CardDatabase(db.All.Append(probe)), LandDeck(def.Cost, 24).Concat(TestHelpers.Deck((def.Id, 4))).ToList(), 2006, oppDeck: TestHelpers.Deck(("forest", 24), (probe.Id, 16)));
        eng.TestWardAblation = TestUnlessAblation;
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 9);
        int source = SetupPaid(eng, 0, def.Id), nth = Math.Max(1, t.Nth);
        int Drawn() => eng.Log.OfType<CardDrawnEvent>().Count(x => x.PlayerIndex == 0);
        int Asked(int from) => eng.Log.Skip(from).OfType<DecisionLoggedEvent>().Count(d => d.Request is OptionalEffectRequest { Cost: not null });
        var was = TestHelpers.AutoOptionalUse;
        try
        {
            foreach (bool pays in new[] { true, false })
            {
                int turn = eng.State.TurnNumber;
                TestHelpers.PassUntil(eng, g => g.State.TurnNumber > turn && g.State.Step == TurnStep.Main1 && g.State.ActivePlayer == 1 && g.Pending is PriorityActionRequest p && p.PlayerIndex == 1);
                TestHelpers.AutoOptionalUse = null;
                for (int n = 1; n <= nth + 1; n++)
                {
                    int card = eng.State.Objects.Values.Where(o => o.OwnerIndex == 1 && o.DefinitionId == probe.Id && o.Zone is Zone.Library or Zone.Hand).Select(o => o.Id).DefaultIfEmpty(-1).Max();
                    if (eng.State.Objects[card].Zone == Zone.Library) { eng.TestMoveObject(card, Zone.Hand); card = TestHelpers.HandCardOf(eng, 1, probe.Id); }
                    int log = eng.Log.Count, drawn = Drawn(), lands = Tapped();
                    TestHelpers.Cast(eng, 1, card);
                    for (int i = 0; i < 12 && eng.Pending is PriorityActionRequest p && !(eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty); i++) TestHelpers.Pass(eng);
                    if (n == nth || t.Nth == 0)
                    {
                        if (eng.Pending is not OptionalEffectRequest { Cost: { } cost } q) throw new Exception($"'unless that player pays': no payment was asked on their spell {n}");
                        if (q.PlayerIndex != 1) throw new Exception($"'unless that player pays': player {q.PlayerIndex} was asked, not the caster");
                        var want = u.Generic is { } g ? Math.Max(0, Amounts.StatOf(eng.State.Objects[source], g.Stat!, eng.State, eng.Cards)) : ManaCost.Parse(u.Mana!).Total;
                        if (cost.Total != want) throw new Exception($"'unless that player pays': asked for {cost}, expected {want}");
                        var r = eng.SubmitDecision(new OptionalEffectResponse(q.RequestId, 1, pays));
                        if (!r.Ok) throw new Exception("'unless that player pays': " + r.Rejection?.Reason);
                        TestHelpers.ResolveAll(eng);
                        if (Drawn() - drawn != (pays ? 0 : e.Value)) throw new Exception($"'unless that player pays': {Drawn() - drawn} card(s) drawn when it was {(pays ? "" : "not ")}paid");
                        if (Tapped() - lands != (pays ? want : 0)) throw new Exception($"'unless that player pays': {Tapped() - lands} mana paid, expected {(pays ? want : 0)}");
                    }
                    else if (Asked(log) > 0 || eng.Pending is OptionalEffectRequest || Drawn() != drawn) throw new Exception($"'their spell {nth} each turn' triggered on spell {n}");
                }
                TestHelpers.AutoOptionalUse = was;
            }
        }
        finally { TestHelpers.AutoOptionalUse = was; }
        Validate(eng);
        return "; the trigger was driven by an opponent's spells: paid once, not paid once" + (t.Nth > 0 ? $", only on spell {nth} of the turn" : "");
        int Tapped() => eng.State.Battlefield.Count(x => eng.State.Objects[x].ControllerIndex == 1 && eng.State.Objects[x].Tapped);
    }

    /// <summary>E1 watcher driver (data-driven): a probe creature from the database whose printed characteristics match every
    /// watcher source (ignoring controller/other) enters under each player in turn; for dies/leaves watchers each probe is then
    /// destroyed with Murder by the other player. Every watcher trigger must have been placed, except one whose source no probe
    /// can match (relation host, token-only) — the note says so.</summary>
    private static string SmokeWatchers(CardDatabase db, CardDefinition def)
    {
        var watchers = def.Triggers!.Where(t => t.Source != null).ToList();
        bool Fits(CardDefinition c, Selector s)
        {
            var subs = (c.Subtypes ?? new List<string>()).Select(SubtypeTable.Normalize).ToList();
            var view = new CharView(0, c.Types ?? new List<string>(), subs,
                c.IsLegendary ? new[] { "Legendary" } : Array.Empty<string>(), false);
            var probe = s with { Controller = null, Other = false, Relation = null };
            return Selectors.Matches(probe, new Candidate(s.Of == "card" ? CandidateKind.Card : CandidateKind.Permanent, -1, view), new SelectorContext(-2, 0));
        }
        var drivable = watchers.Where(t => t.Source!.Relation == null && t.Source.Token != true).ToList();
        var probeDef = db.All.Where(c => c.Supported && c.IsCreature && !c.IsLegendary && c.Triggers == null && c.Statics == null
                && c.Replacements == null && c.Activated == null && c.Cost != null && c.Cost.Total <= 4 && c.Toughness >= 2
                && drivable.All(t => Fits(c, t.Source!)))
            .OrderBy(c => c.Id == "grizzly" ? 0 : 1).ThenBy(c => c.Cost!.Total).ThenBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
        if (probeDef == null && drivable.Count > 0 && drivable.All(t => t.On(TriggerEvent.EntersBattlefield) && !t.Source!.AnyOf.IsDefaultOrEmpty && t.Source.AnyOf.Any(x => x.Self)))
        { // E8a: "~ or another ... enters": its own entry is the event
            var own = NewGame(db, LandDeck(def.Cost, 20).Concat(TestHelpers.Deck((def.Id, 4))).ToList(), 2004);
            TestHelpers.KeepAllMulligans(own); TestHelpers.AdvanceRamping(own, 7);
            SetupPaid(own, 0, def.Id);
            int placed = own.Log.OfType<TriggerPlacedEvent>().Count(e => e.DefinitionId == def.Id);
            if (placed != drivable.Count) throw new Exception($"watcher trigger placed {placed} times on the card's own entry, expected {drivable.Count}");
            Validate(own);
            return "; watcher trigger(s) driven by the card's own entry";
        }
        if (probeDef == null && drivable.Count > 0 && drivable.All(t => t.On(TriggerEvent.EntersBattlefield) && t.Source!.Of == "permanent") && DriveEntries(db, def, drivable) is string entries) return entries;
        if (probeDef == null && DriveUnlessPaid(db, def, drivable) is string unpaid) return unpaid;
        if (probeDef == null) return "; watcher trigger(s) not driven (no probe creature matches their source)";
        string land = LandFor(def.Cost), pland = LandFor(probeDef.Cost);
        // 0.3.42 (§6): a castFromGraveyard trigger needs a matching card in its controller's graveyard to be put on the stack (603.3d).
        var gyTrig = drivable.FirstOrDefault(t => t.Effect == CardEffect.CastFromGraveyard && t.TargetSpec != null);
        CardDefinition? gyDef = null;
        if (gyTrig != null)
        {
            using var gd = System.Text.Json.JsonDocument.Parse(gyTrig.TargetSpec!);
            var gsel = Selectors.Parse(gd.RootElement) with { Controller = null };
            gyDef = db.All.Where(c => c.Supported && !c.IsLand && c.Cost != null && c.Cost.Total <= 4 && Selectors.Matches(gsel, new Candidate(CandidateKind.Card, -1,
                    new CharView(0, c.Types ?? new List<string>(), c.Subtypes ?? new List<string>(), c.IsLegendary ? new[] { "Legendary" } : Array.Empty<string>(), false, c.Name)), new SelectorContext(-1, 0)))
                .OrderBy(c => c.Cost!.Total).ThenBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
            if (gyDef == null) return "; watcher trigger(s) not driven (no card matches the graveyard target)";
        }
        var mine = LandDeck(def.Cost, 12).Concat(TestHelpers.Deck((pland, 6), ("swamp", 6), (def.Id, 3), (probeDef.Id, 6), ("murder", 4))).ToList();
        if (gyDef != null) mine.AddRange(TestHelpers.Deck((gyDef.Id, 4)));
        var opp = TestHelpers.Deck((pland, 8), ("swamp", 12), (probeDef.Id, 6), ("murder", 4));
        var eng = GameEngine.NewGame(new NewGameOptions { PlayerCount = 2, Decklists = new List<List<string>> { mine, opp }, Seed = 2003, Cards = db });
        TestHelpers.KeepAllMulligans(eng);
        TestHelpers.AdvanceRamping(eng, 7);
        int me = SetupPaid(eng, 0, def.Id);
        var probes = new List<(int Player, int Id)>();
        foreach (int p in new[] { 0, 1 }) probes.Add((p, TestHelpers.SetupCreature(eng, p, probeDef.Id)));
        if (watchers.Any(t => t.On(TriggerEvent.Dies) || t.On(TriggerEvent.LeavesBattlefield)))
            foreach (var (p, id) in probes)
            {
                int q = 1 - p;
                TestHelpers.DrawUntilHas(eng, q, "murder", 1);
                TestHelpers.GoToMainFor(eng, q);
                EnsureMana(eng, q, new ManaCost(0, 0, 2, 0, 0, 0, 1));
                int m = TestHelpers.HandCardOf(eng, q, "murder");
                if (m < 0) throw new Exception("watcher driver: never drew Murder");
                if (!eng.State.Battlefield.Contains(id)) continue;
                TestHelpers.Cast(eng, q, m, id);
                TestHelpers.ResolveAll(eng);
            }
        if (watchers.Any(t => t.On(TriggerEvent.LeavesGraveyard))) // E9a row 6: a probe card goes to the graveyard, then to its owner's hand
            foreach (var (p, id) in probes)
            {
                eng.TestMoveObject(id, Zone.Graveyard); TestHelpers.ResolveAll(eng);
                eng.TestMoveObject(eng.State.Players[p].Graveyard.Last(x => eng.State.Objects[x].DefinitionId == probeDef.Id), Zone.Hand); TestHelpers.ResolveAll(eng);
            }
        // 0.3.26: combat watcher events (attacks, blocks, becomes blocked, deals / is dealt combat damage): fresh probes meet in
        // two combats, player 0's probe attacking and player 1's blocking, then the other way round (each side's watcher sees its
        // own creature attack, block, become blocked, deal and be dealt damage).
        var combatEvents = new[] { TriggerEvent.Attacks, TriggerEvent.Blocks, TriggerEvent.BecomesBlocked, TriggerEvent.DealsDamage, TriggerEvent.IsDealtDamage,
            TriggerEvent.BecomesTapped }; // 0.3.38 (§7.1): an attacking probe becomes tapped
        if (gyDef != null)
        {
            TestHelpers.GoToMainFor(eng, 0);
            TestHelpers.DrawUntilHas(eng, 0, gyDef.Id, 1);
            eng.TestMoveObject(TestHelpers.HandCardOf(eng, 0, gyDef.Id), Zone.Graveyard);
        }
        if (drivable.Any(t => combatEvents.Any(t.On)))
            foreach (int ap in new[] { 0, 1 })
            {
                int a = TestHelpers.SetupCreature(eng, ap, probeDef.Id), b = TestHelpers.SetupCreature(eng, 1 - ap, probeDef.Id);
                MeetInCombat(eng, ap, a, b, $"watcher driver: probe {probeDef.Id} can't attack or be blocked");
            }
        // 0.3.45 (C4 review, Dragonborn Champion): a dealsDamage watcher with `amountAtLeast` N needs one source to deal N or more in one
        // event: player 0's probe gets +N/+0 (a test-only resolution effect, logged like every effect, so replay holds) and attacks
        // player 1 alone, unblocked (a player recipient; the probe pair above only meets in blocked combats).
        int need = TestB5CheckerAblation == B5CheckerAblation.AmountAtLeast ? 0 : drivable.Where(t => t.On(TriggerEvent.DealsDamage)).Select(t => t.AmountAtLeast).DefaultIfEmpty(0).Max();
        // E9b: "a source an opponent controls": player 1's probe attacks the watcher's controller instead.
        int hitter = drivable.Any(t => t.AmountAtLeast > 0 && t.Source?.Controller == "opponent") ? 1 : 0;
        if (need > 0)
        {
            int big = TestHelpers.SetupCreature(eng, hitter, probeDef.Id);
            eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, big, probeDef.Id, "pump", need, 0, "", "indefinite", null, false, seq,
                Origin: "resolution", AffectedIds: ImmutableArray.Create(big), CreatedTurn: eng.State.TurnNumber));
            DeclareSingleAttack(eng, hitter, big, 1 - hitter);
            TestHelpers.FinishCombat(eng);
            TestHelpers.ResolveAll(eng);
        }
        if (drivable.Any(t => t.On(TriggerEvent.AttacksUnblocked))) // D105: each side's probe attacks and isn't blocked
            foreach (int ap in new[] { 0, 1 })
            {
                DeclareSingleAttack(eng, ap, TestHelpers.SetupCreature(eng, ap, probeDef.Id), 1 - ap);
                TestHelpers.FinishCombat(eng);
                TestHelpers.ResolveAll(eng);
            }
        // A dealsDamage watcher whose recipient is a player: the probes above only met in blocked combats, so one probe also hits a player.
        if (drivable.Any(t => t.On(TriggerEvent.DealsDamage) && t.AmountAtLeast == 0 && t.Recipient != null))
        {
            int by = drivable.Any(t => t.On(TriggerEvent.DealsDamage) && t.Source!.Controller == "opponent") ? 1 : 0;
            DeclareSingleAttack(eng, by, TestHelpers.SetupCreature(eng, by, probeDef.Id), 1 - by);
            TestHelpers.FinishCombat(eng);
            TestHelpers.ResolveAll(eng);
        }
        foreach (var t in drivable)
            if (Untargeted(eng, def) == 0 && !eng.Log.OfType<TriggerPlacedEvent>().Any(e => e.DefinitionId == def.Id && eng.Log.OfType<TriggerQueuedEvent>()
                    .Any(q => q.Trigger.TriggerId == e.TriggerId && q.Trigger.TriggerName.Contains("(watcher"))))
                throw new Exception($"watcher trigger ({t.Event}) never placed on the stack (probe {probeDef.Id})");
        if (gyDef != null && !eng.Log.OfType<PlayPermissionGrantedEvent>().Any(e => e.FromGraveyard))
            throw new Exception($"castFromGraveyard granted no permission (card {gyDef.Id})");
        Validate(eng);
        return $"; watcher trigger(s) driven with probe {probeDef.Id}" + (drivable.Count < watchers.Count ? " (some not drivable: relation host or token-only)" : "");
    }

    /// <summary>Replacement driver (hook slice): every replacement on the card
    /// generates one entry on ETB (fields mirror the ability, timestamp is the
    /// entering move's Seq). Live probes per kind: draw-skip via a turn-draw
    /// window, preventDamage via combat (unblocked at the controller for
    /// player-directed sets, blocked-by-source for creature-directed sets),
    /// dies/zoneChange via Murder (skip leaves the victim, moveZone lands in
    /// the destination). lifeGain/lifeLoss have no producers in the stage set:
    /// creation + duration + describe only (live coverage in ReplacementTests).
    /// Duration behavior: untilEndOfTurn expires in cleanup (no live probes —
    /// same-turn coverage lives in ReplacementTests), whileSourceRemains
    /// retires with its source, asLongAs re-probes closed. Post-expiry/retire/
    /// gate/exhaust re-probes assert unreplaced outcomes (draws resume, full
    /// damage, normal graveyard). Scope/target pairs that can never match in
    /// this engine's semantics fail loudly with guidance.</summary>
    private static string ValidateReplacements(CardDatabase db, GameEngine eng, CardDefinition def, int sourceId)
    {
        var all = def.Replacements ?? Enumerable.Empty<ReplacementDef>().ToList();
        // C1: entersBattlefield self entries never become stored entries (they act as the object enters, 614.12); their smoke
        // is the source's own entering move. The rest of this driver covers the stored kinds.
        string entryNote = ValidateEntryReplacements(eng, def, sourceId, all.Where(r => r.ReplacesEvent == DslVocabulary.EntryEvent).ToList());
        var reps = all.Where(r => r.ReplacesEvent != DslVocabulary.EntryEvent).ToList();
        if (reps.Count == 0) { AssertReplayEqual(eng); return entryNote; }
        return entryNote + ValidateStoredReplacements(db, eng, def, sourceId, reps);
    }

    /// <summary>C1 smoke: the source's entering move carries each unconditional entry modification (an enterTapped/enterUntapped
    /// pair is order-dependent, 616.1, and an `unless` depends on the board: those are reported, not asserted), and each applied
    /// modification is logged with the source's synthesised self-entry id.</summary>
    private static string ValidateEntryReplacements(GameEngine eng, CardDefinition def, int sourceId, List<ReplacementDef> entries)
    {
        if (entries.Count == 0) return "";
        // 0.3.38 (D71, 614.1d): a scope `other` entry modifies other permanents entering, not this one: probed with one of them.
        string otherNote = entries.Any(r => r.Scope == "other") ? ProbeOtherEntries(eng, sourceId, entries.Where(r => r.Scope == "other").ToList()) : "";
        entries = entries.Where(r => r.Scope != "other").ToList();
        if (entries.Count == 0) return otherNote;
        var enter = eng.Log.OfType<ObjectMovedZoneEvent>().FirstOrDefault(m => m.NewObject.Id == sourceId && m.NewObject.Zone == Zone.Battlefield);
        if (enter == null) return $"; {entries.Count} entry replacement(s): entering move not observed";
        var applied = eng.Log.OfType<ReplacementAppliedEvent>().Where(a => a.TargetEventSeq == enter.Seq
            && ReplacementEngine.DecodeSelfEntryId(a.ReplacementId)?.OldObjectId == enter.OldObjectId).ToList();
        bool both = entries.Any(r => r.InsteadNode == "enterTapped") && entries.Any(r => r.InsteadNode == "enterUntapped");
        // 0.3.38 (D71, 707.5, 616.1c): "enter as a copy" is the engine's copy step, logged as a CopiedEvent on the entering object
        // (not as a replacement application); once copied, the copied definition's entries apply instead of the card's (616.1f).
        string copyNote = "";
        if (entries.Any(r => r.InsteadNode == "enterAsCopy"))
        {
            var copied = eng.Log.OfType<CopiedEvent>().FirstOrDefault(c => c.Entry.ObjectId == sourceId);
            if (copied == null) throw new Exception("enterAsCopy: the source entered without copying (a matching permanent was on the battlefield)");
            if (copied.Entry.CopiedDefId == CheckCardHelpers.CopyId(def) && !eng.Log.OfType<ContinuousCreatedEvent>().Any(c => c.Effect.SourceObjectId == sourceId && c.Effect.SourceDefId == copied.Entry.CopiedDefId))
                throw new Exception("enterAsCopy: the copy doesn't have the copied static ability (707.2)");
            copyNote = $"; entered as a copy of {copied.Entry.CopiedDefId}";
            entries = entries.Where(r => r.InsteadNode != "enterAsCopy").ToList();
            if (copied.Entry.CopiedDefId != def.Id) entries.Clear();
        }
        foreach (var r in entries.Where(r => r.Unless == null))
        {
            if (r.InsteadNode == "enterTapped" && !both && !enter.NewObject.Tapped) throw new Exception("enterTapped: the source entered untapped");
            if (r.InsteadNode == "enterUntapped" && !both && enter.NewObject.Tapped && !def.EntersTapped) throw new Exception("enterUntapped: the source entered tapped");
            if (r.InsteadNode == "enterWithCounters" && NamedCounters.CountOf(enter.NewObject, r.CounterKind ?? "p1p1") < r.InsteadAmount) // D107: loyalty
                throw new Exception($"enterWithCounters {r.InsteadAmount}: the source entered with {NamedCounters.CountOf(enter.NewObject, r.CounterKind ?? "p1p1")}");
            if (!applied.Any(a => a.Kind == r.InsteadNode)) throw new Exception($"entry replacement {r.InsteadNode} never logged as applied");
        }
        int conditional = entries.Count(r => r.Unless != null);
        return $"; entry replacements ok ({applied.Count} applied on entry{(conditional > 0 ? $", {conditional} with unless judged on the board" : "")})" + copyNote + otherNote;
    }

    /// <summary>0.3.38 (D71, 614.1d, 614.12): each scope `other` entry is probed by a permanent it affects entering: a stage
    /// creature (Grizzly Bears) or a basic land, under the controller its `affected` names (an opponent when none), which must be
    /// modified (enterTapped: enters tapped) with the application logged under this entry's id. A selector the stage can't meet is
    /// reported, not asserted.</summary>
    private static string ProbeOtherEntries(GameEngine eng, int sourceId, List<ReplacementDef> others)
    {
        int probed = 0;
        var notes = new List<string>();
        foreach (var r in others)
        {
            var aff = r.Affected;
            var types = aff == null || aff.Types.IsDefault ? new List<string>() : aff.Types.ToList();
            int player = aff?.Controller == "you" ? 0 : 1;
            bool creature = types.Count == 0 || types.SequenceEqual(new[] { "Creature" });
            bool land = types.SequenceEqual(new[] { "Land" });
            bool plain = aff == null || ((aff.Subtypes.IsDefaultOrEmpty) && aff.Supertypes.IsDefaultOrEmpty && aff.Keywords.IsDefaultOrEmpty && aff.Token != true); // D106: the probe is a nontoken creature
            if (!(creature || land) || !plain) { notes.Add($"{r.InsteadNode} for others not driven (no stage permanent meets its selector)"); continue; }
            if (creature && player == 0 && !eng.State.Players[0].Library.Concat(eng.State.Players[0].Hand).Any(id => eng.State.Objects[id].DefinitionId == "grizzly"))
            { notes.Add($"{r.InsteadNode} for your creatures not driven (no stage creature in the smoke deck)"); continue; }
            int mark = eng.Log.Count;
            int entered;
            if (creature) entered = TestHelpers.SetupCreature(eng, player, "grizzly");
            else
            {
                string basic = eng.State.Players[player].Library.Concat(eng.State.Players[player].Hand).Select(id => eng.State.Objects[id].DefinitionId)
                    .FirstOrDefault(d => Basics.Any(b => string.Equals(b.Land, d, StringComparison.OrdinalIgnoreCase))) ?? throw new Exception("other-scope entry probe: no basic land to play");
                PlayBasic(eng, basic, player);
                entered = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Last(m => m.NewObject.Zone == Zone.Battlefield && m.NewObject.ControllerIndex == player).NewObject.Id;
            }
            var move = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().LastOrDefault(m => m.NewObject.Id == entered && m.NewObject.Zone == Zone.Battlefield)
                ?? throw new Exception("other-scope entry probe: the probe never entered");
            if (r.InsteadNode == "enterTapped" && !move.NewObject.Tapped) throw new Exception($"enterTapped (others): player {player}'s entering {(creature ? "creature" : "land")} entered untapped");
            if (!eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(a => a.TargetEventSeq == move.Seq && a.Kind == r.InsteadNode))
                throw new Exception($"entry replacement {r.InsteadNode} (others) never logged as applied");
            probed++;
            Validate(eng);
        }
        return $"; other-scope entries ok ({probed} probed{(notes.Count > 0 ? "; " + string.Join("; ", notes) : "")})";
    }

    private static string ValidateStoredReplacements(CardDatabase db, GameEngine eng, CardDefinition def, int sourceId, List<ReplacementDef> reps)
    {
        // Satisfy asLongAs-controls clauses first (data-driven, like intervening-if).
        foreach (var r in reps)
        {
            if (r.Duration == "asLongAs" && r.WhileControlsDef != null
                && !eng.State.Battlefield.Any(id => eng.State.Objects.TryGetValue(id, out var oo)
                    && oo.DefinitionId == r.WhileControlsDef && oo.ControllerIndex == 0))
                SetupNamed(eng, db, 0, r.WhileControlsDef);
        }
        // controlsCommander gates: the commander IS this card, so a second
        // copy holds the gate open during the live probes.
        if (reps.Any(r => r.WhileRequiresCommander)
            && !eng.State.Battlefield.Any(id => eng.State.Objects.TryGetValue(id, out var oo)
                && oo.DefinitionId == def.Id && oo.ControllerIndex == 0 && id != sourceId))
            SetupPaid(eng, 0, def.Id);
        bool sourceAlive = eng.State.Battlefield.Contains(sourceId);
        var created = eng.Log.OfType<ReplacementCreatedEvent>()
            .Where(e => e.Effect.SourceObjectId == sourceId).ToList();
        if (sourceAlive && created.Count != reps.Count)
            throw new Exception($"replacements created {created.Count} != {reps.Count}");
        if (!sourceAlive && created.Count == 0)
            throw new Exception("source died but no replacement was ever created");
        // Field mirror + timestamp rule (614: entry stamped with the entering event's Seq).
        var enterMove = eng.Log.OfType<ObjectMovedZoneEvent>()
            .FirstOrDefault(m => m.NewObject.Id == sourceId && m.NewObject.Zone == Zone.Battlefield);
        foreach (var c in created)
        {
            var rd = reps.FirstOrDefault(r => r.ReplacesEvent == c.Effect.ReplacesEvent
                && r.InsteadNode == c.Effect.InsteadNode && r.Duration == c.Effect.Duration);
            if (rd == null) throw new Exception($"created replacement #{c.Effect.Id} matches no ability");
            if (c.Effect.Scope != rd.Scope || c.Effect.FromZone != rd.FromZone || c.Effect.ToZone != rd.ToZone
                || c.Effect.InsteadAmount != rd.InsteadAmount || c.Effect.InsteadDoubles != rd.InsteadDoubles || c.Effect.InsteadTarget != rd.InsteadTarget
                || c.Effect.InsteadDestination != rd.InsteadDestination || c.Effect.DamageScope != rd.DamageScope
                || c.Effect.WhileControlsDef != rd.WhileControlsDef
                || c.Effect.WhileRequiresCommander != rd.WhileRequiresCommander
                || c.Effect.SourceDefId != def.Id)
                throw new Exception($"created replacement #{c.Effect.Id} fields differ from the ability");
            if (c.Effect.ShieldRemaining != c.Effect.InsteadAmount)
                throw new Exception($"created replacement #{c.Effect.Id} shield not installed");
            if (enterMove != null && c.Effect.Timestamp != enterMove.Seq)
                throw new Exception($"replacement #{c.Effect.Id} timestamp {c.Effect.Timestamp} != entering move {enterMove.Seq}");
        }
        string note = $"; replacements ok ({created.Count} created)";
        if (!sourceAlive)
        {
            // Died during the trigger smoke (both triggers + replacements):
            // every entry must have retired with the source.
            AssertReplacementsRetired(eng, created.Select(c => c.Effect.Id).ToList());
            return note + "; source dead, retired";
        }
        // untilEndOfTurn entries never survive to a live probe (they expire at
        // the entering turn's cleanup): assert expiry, probe the rest live.
        var eotIds = created.Where(c => c.Effect.Duration == "untilEndOfTurn").Select(c => c.Effect.Id).ToList();
        if (eotIds.Count > 0)
        {
            int t0 = eng.State.TurnNumber;
            TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1
                && e.Pending is PriorityActionRequest, 1200);
            TestHelpers.ResolveAll(eng);
            var expired = eng.Log.OfType<ReplacementExpiredEvent>().Select(e => e.EffectId).ToHashSet();
            foreach (int id in eotIds)
                if (!expired.Contains(id)) throw new Exception($"until-end-of-turn replacement #{id} never expired");
            note += "; untilEndOfTurn expired";
            if (created.All(c => c.Effect.Duration == "untilEndOfTurn"))
            {
                AssertReplayEqual(eng);
                return note;
            }
        }
        // Live probes, in ability order. A self-scope death probe ends the
        // source: assert retirement and stop (buddy entries are out of scope
        // for the smoke; ReplacementTests covers multi-source boards).
        foreach (var r in reps.Where(r => r.Duration != "untilEndOfTurn"))
        {
            if (r.WhileTurn != null) note += ProbeTurnGate(db, eng, def, sourceId, r); // 0.3.31: both turns
            else
            {
                ProbeReplacementLive(db, eng, def, sourceId, r, expectApply: true);
                note += $"; {r.ReplacesEvent}/{r.InsteadNode} applied";
            }
            if (!eng.State.Battlefield.Contains(sourceId))
            {
                AssertReplacementsRetired(eng, created.Where(c => c.Effect.Duration != "untilEndOfTurn").Select(c => c.Effect.Id).ToList());
                AssertReplayEqual(eng);
                return note + "; source left, retired";
            }
        }
        // Duration behavior for the surviving source.
        if (reps.Any(r => r.Duration == "whileSourceRemains"))
        {
            OpponentMurders(eng, sourceId);
            if (eng.State.Battlefield.Contains(sourceId)) throw new Exception("source survived Murder");
            AssertReplacementsRetired(eng, created.Select(c => c.Effect.Id).ToList());
            note += "; whileSourceRemains retired";
            AssertReplayEqual(eng);
            return note;
        }
        var gate = reps.FirstOrDefault(r => r.Duration == "asLongAs" && r.WhileTurn == null); // a turn gate was probed on both turns above
        if (gate != null)
        {
            // Close the gate (named permanent, or the buddy copy for
            // controlsCommander), then re-probe: entries stay, nothing applies.
            if (gate.WhileRequiresCommander)
            {
                int buddy = eng.State.Battlefield.FirstOrDefault(id => id != sourceId
                    && eng.State.Objects.TryGetValue(id, out var bo) && bo.DefinitionId == def.Id && bo.ControllerIndex == 0);
                if (buddy == 0) throw new Exception("commander buddy copy missing for gate-close");
                OpponentMurders(eng, buddy);
            }
            else if (gate.WhileControlsDef != null)
            {
                int victim = eng.State.Battlefield.FirstOrDefault(id => eng.State.Objects.TryGetValue(id, out var vo)
                    && vo.DefinitionId == gate.WhileControlsDef && vo.ControllerIndex == 0);
                if (victim == 0) throw new Exception("named while permanent missing for gate-close");
                OpponentMurders(eng, victim);
            }
            int appliedBefore = eng.Log.OfType<ReplacementAppliedEvent>().Count();
            foreach (var r in reps.Where(r => r.Duration != "untilEndOfTurn" && r.WhileTurn == null))
                ProbeReplacementLive(db, eng, def, sourceId, r, expectApply: false);
            int appliedAfter = eng.Log.OfType<ReplacementAppliedEvent>().Count();
            if (appliedAfter != appliedBefore)
                throw new Exception("gated-off replacement still applied after its while closed");
            foreach (int id in created.Select(c => c.Effect.Id))
                if (!eng.State.ReplacementEffects.Any(e => e.Id == id))
                    throw new Exception($"gated-off replacement #{id} should stay listed (gate closes reads, not entries)");
            note += "; asLongAs gate closed";
        }
        AssertReplayEqual(eng);
        return note;
    }

    /// <summary>0.3.31 (ruling 767b7d2): a `turn`-gated damage prevention (the loader allows the gate on damage only). The
    /// opponent's-turn probe (they attack) applies exactly when `whose` is `opponent`; for `whose: you` the your-turn probe has
    /// the source attack and an opponent's creature block it (creature-directed targets). A player-directed `you` gate has no
    /// your-turn producer in the stage set (it would need a noncombat source): the note says so.</summary>
    private static string ProbeTurnGate(CardDatabase db, GameEngine eng, CardDefinition def, int sourceId, ReplacementDef r)
    {
        if (!(r.ReplacesEvent == "damage" && r.InsteadNode == "preventDamage"))
            throw new Exception($"turn gate on replaces {r.ReplacesEvent} + instead {r.InsteadNode} has no smoke probe");
        bool theirs = r.WhileTurn == "opponent";
        ProbeReplacementLive(db, eng, def, sourceId, r, expectApply: theirs);
        string note = $"; damage/preventDamage on the opponent's turn {(theirs ? "applied" : "not applied (gate)")}";
        if (theirs || !eng.State.Battlefield.Contains(sourceId)) return note;
        if (r.InsteadTarget is not ("self" or "eachCreature")) return note + "; your-turn probe not run (player-directed: no noncombat source)";
        if (!EffectHooks.IsCreatureDerived(eng.State.Objects[sourceId], eng.State, db)) return note + "; your-turn probe not run (the source is not a creature)";
        int mark = eng.Log.Count;
        int blocker = TestHelpers.SetupCreature(eng, 1, "grizzly");
        if (Menace(eng, sourceId)) TestHelpers.SetupCreature(eng, 1, "grizzly"); // 0.3.38 (702.111b): a second blocker
        if (!eng.State.Objects.TryGetValue(blocker, out var bo)) throw new Exception("opponent bear missing");
        int raw = EffectHooks.FullPower(bo, eng.State, db);
        int dmgBefore = eng.State.Objects[sourceId].Damage;
        DeclareSingleAttack(eng, 0, sourceId, 1);
        TestHelpers.FinishCombat(eng, dbr => BlockWith(eng, dbr, blocker, sourceId));
        TestHelpers.ResolveAll(eng);
        var dev = eng.Log.Skip(mark).OfType<DamageDealtEvent>().FirstOrDefault(d => d.RecipientObjectId == sourceId && d.IsCombat)
            ?? throw new Exception("no combat damage event for the blocked source");
        CheckPreventedFold(eng, def.Id, mark, dev, raw, expectApply: true);
        if (eng.State.Objects.TryGetValue(sourceId, out var so) && so.Damage != dmgBefore + dev.Amount)
            throw new Exception($"source damage {so.Damage} != {dmgBefore} + dealt {dev.Amount}");
        return note + "; on your turn applied";
    }

    /// <summary>One live probe for a single replacement ability. expectApply:
    /// the replacement must apply (assert the rewritten outcome); otherwise it
    /// must not apply (assert the natural outcome and no new applications).
    /// Each call sets up its own victims/attackers so probes compose.</summary>
    private static void ProbeReplacementLive(CardDatabase db, GameEngine eng, CardDefinition def, int sourceId, ReplacementDef r, bool expectApply)
    {
        int mark = eng.Log.Count;
        switch (r.ReplacesEvent)
        {
            case "draw" when r.InsteadNode == "skip":
                ProbeDrawSkip(eng, mark, expectApply);
                break;
            case "draw" when r.InsteadNode == "draw":
                ProbeDrawInstead(eng, mark, r, expectApply);
                break;
            case "damage" when r.InsteadNode == "preventDamage":
                ProbePreventDamage(db, eng, def, sourceId, r, mark, expectApply);
                break;
            case "damage" when r.InsteadNode == "addDamage" && TestB5CheckerAblation != B5CheckerAblation.AddDamage: // 0.3.45 (C4 review finding)
                ProbeAddDamage(db, eng, def, r, mark, expectApply);
                break;
            case "dies":
            case "zoneChange" when r.InsteadNode is "skip" or "moveZone":
                ProbeZoneReplace(eng, sourceId, r, mark, expectApply);
                break;
            case "draw" when r.InsteadNode == "createToken":
            case "damage" when r.InsteadNode is "draw" or "gainLife" or "createToken":
            case "lifeGain" when r.InsteadNode == "gainLife":
            case "lifeLoss":
                // No dedicated live producers in the stage set for these shapes
                // (gainLoss has none at all; cross-kind draw→token and
                // damage→draw/gainLife/token live in CrossKindInsteadTests):
                // creation + duration + describe carry the smoke here.
                if (expectApply && r.InsteadNode != "skip" && r.InsteadNode != "gainLife" && r.InsteadNode != "draw" && r.InsteadNode != "createToken")
                    throw new Exception($"replaces {r.ReplacesEvent} needs instead skip/gainLife/draw/createToken in the hook slice");
                break;
            default:
                throw new Exception($"replacement probe: replaces {r.ReplacesEvent} + instead {r.InsteadNode} has no smoke probe");
        }
        if (!expectApply)
        {
            var fam = FamilyIds(eng, def.Id);
            foreach (var a in eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>())
                if (fam.Contains(a.ReplacementId))
                    throw new Exception($"replacement #{a.ReplacementId} applied while closed/expired");
        }
    }

    /// <summary>All live entry ids from this card definition (source + buddy
    /// copies): the family whose applications one probe may consume.</summary>
    private static HashSet<int> FamilyIds(GameEngine eng, string defId)
    {
        var made = eng.Log.OfType<ReplacementCreatedEvent>()
            .Where(e => e.Effect.SourceDefId == defId).Select(e => e.Effect.Id).ToHashSet();
        var gone = eng.Log.OfType<ReplacementRetiredEvent>().Select(e => e.EffectId).ToHashSet();
        gone.UnionWith(eng.Log.OfType<ReplacementExpiredEvent>().Select(e => e.EffectId));
        made.ExceptWith(gone);
        return made;
    }

    private static void AssertReplacementsRetired(GameEngine eng, List<int> ids)
    {
        var retired = eng.Log.OfType<ReplacementRetiredEvent>().Select(e => e.EffectId).ToHashSet();
        foreach (int id in ids)
            if (!retired.Contains(id))
                throw new Exception($"replacement #{id} never retired when its source left");
    }

    private static void AssertReplayEqual(GameEngine eng)
    {
        var rebuilt = GameEngine.RebuildFromLog(eng.Log.ToList());
        if (!GameSerialization.StatesEqual(eng.State, rebuilt))
            throw new Exception("replay-from-log must equal live state");
    }

    /// <summary>Draw-skip probe: exactly one player-0 draw step sits between
    /// opponent Main1 and the next Main1; it must vanish (or resume).</summary>
    private static void ProbeDrawSkip(GameEngine eng, int mark, bool expectApply)
    {
        TestHelpers.GoToMainFor(eng, 1);
        int before = eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0);
        int t = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t && e.State.Step == TurnStep.Main1
            && e.Pending is PriorityActionRequest, 1200);
        int got = eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0) - before;
        if (expectApply && got != 0) throw new Exception($"draw replacement skipped nothing ({got} draws happened)");
        if (!expectApply && got != 1) throw new Exception($"draws did not resume after close/expiry ({got} draws, want 1)");
        if (expectApply)
        {
            if (!eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(a => a.Kind == "skip"))
                throw new Exception("no skip application logged for the drawn card");
        }
    }

    /// <summary>Draw-substitution probe: exactly one player-0 draw step sits
    /// between opponent Main1 and the next Main1; the single draw must fan
    /// out into InsteadAmount substituted draws (each a real CardDrawnEvent),
    /// with one "draw"-kind application logged (or resume to exactly 1).</summary>
    private static void ProbeDrawInstead(GameEngine eng, int mark, ReplacementDef r, bool expectApply)
    {
        TestHelpers.GoToMainFor(eng, 1);
        int before = eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0);
        int t = eng.State.TurnNumber;
        TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t && e.State.Step == TurnStep.Main1
            && e.Pending is PriorityActionRequest, 1200);
        int got = eng.Log.OfType<CardDrawnEvent>().Count(d => d.PlayerIndex == 0) - before;
        if (expectApply && got != r.InsteadAmount)
            throw new Exception($"draw substitution fanned to {got} draws, want {r.InsteadAmount}");
        if (!expectApply && got != 1) throw new Exception($"draws did not resume after close/expiry ({got} draws, want 1)");
        if (expectApply)
        {
            var apps = eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Where(a => a.Kind == "draw").ToList();
            if (apps.Count != 1) throw new Exception($"want exactly 1 draw-substitution application, got {apps.Count}");
        }
    }
    /// <summary>Prevent-damage probe: unblocked at the controller for
    /// player-directed sets, blocked-by-source for creature-directed sets.
    /// Folds shield consumption across the whole card family in log order.</summary>
    private static void ProbePreventDamage(CardDatabase db, GameEngine eng, CardDefinition def, int sourceId, ReplacementDef r, int mark, bool expectApply)
    {
        bool playerDirected = r.InsteadTarget is "you" or "eachPlayer" or "eachOpponent";
        bool selfScope = r.Scope == "self";
        int attacker = TestHelpers.SetupCreature(eng, 1, "grizzly");
        if (!eng.State.Objects.TryGetValue(attacker, out var ao))
            throw new Exception("opponent bear missing");
        int raw = EffectHooks.FullPower(ao, eng.State, db);
        if (raw <= 0) throw new Exception("attacker has no power to prevent");
        int lifeBefore = eng.State.Players[0].Life;
        int dmgBefore = eng.State.Objects.TryGetValue(sourceId, out var so0) ? so0.Damage : 0;
        if (playerDirected)
        {
            // (you|each, you|eachPlayer) hit player 0; (each, eachOpponent)
            // hits player 1. Anything else player-directed is a dead combo.
            int defender;
            if ((r.Scope is "you" or "each" && r.InsteadTarget is "you" or "eachPlayer")
                || (r.Scope == "you" && r.InsteadTarget == "eachPlayer")) defender = 0;
            else if (r.Scope == "each" && r.InsteadTarget == "eachOpponent") defender = 1;
            else throw new Exception($"replacement scope '{r.Scope}' + target '{r.InsteadTarget}' can never match (use scope each for opponent sets)");
            if (selfScope) throw new Exception($"replacement scope 'self' + target '{r.InsteadTarget}' can never match (self is the source object, not a player)");
            DeclareSingleAttack(eng, 1, attacker, defender);
            TestHelpers.FinishCombat(eng);
            TestHelpers.ResolveAll(eng);
            var dev = eng.Log.Skip(mark).OfType<DamageDealtEvent>()
                .FirstOrDefault(d => d.RecipientPlayerIndex == defender && d.IsCombat);
            if (dev == null) throw new Exception("no combat damage event for the defender");
            CheckPreventedFold(eng, def.Id, mark, dev, raw, expectApply);
            if (defender == 0 && eng.State.Players[0].Life != lifeBefore - dev.Amount)
                throw new Exception($"player 0 life {eng.State.Players[0].Life} != {lifeBefore} - dealt {dev.Amount}");
        }
        else
        {
            // Creature-directed (self/eachCreature): the source blocks.
            if (r.InsteadTarget is not ("self" or "eachCreature"))
                throw new Exception($"replacement scope '{r.Scope}' + target '{r.InsteadTarget}' can never match (use scope each for opponent sets)");
            DeclareSingleAttack(eng, 1, attacker, 0);
            TestHelpers.FinishCombat(eng, dbr => BlockWith(eng, dbr, sourceId, attacker));
            TestHelpers.ResolveAll(eng);
            var dev = eng.Log.Skip(mark).OfType<DamageDealtEvent>()
                .FirstOrDefault(d => d.RecipientObjectId == sourceId && d.IsCombat);
            if (dev == null) throw new Exception("no combat damage event for the source");
            CheckPreventedFold(eng, def.Id, mark, dev, raw, expectApply);
            if (eng.State.Objects.TryGetValue(sourceId, out var so))
            {
                if (so.Damage != dmgBefore + dev.Amount)
                    throw new Exception($"source damage {so.Damage} != {dmgBefore} + dealt {dev.Amount}");
            }
            // Else the source died taking the unprevented remainder: the live
            // loop asserts retirement of its entries and stops.
        }
    }

    /// <summary>Fold shield consumption across the card family in log order:
    /// prevented = raw - dealt. Every application must prevent a positive
    /// amount off the running remaining; exhaustion retires immediately.
    /// Remaining is folded from installed amounts through ALL earlier
    /// applications (probes compose: later probes start from live shields).
    /// 0.3.31 (615.10, ruling 767b7d2): a permanent's prevention (and any "all") is never counted: its applications state no
    /// remaining amount and never retire it; in the window it prevents at most its amount ("all": the rest).</summary>
    private static void CheckPreventedFold(GameEngine eng, string defId, int mark, DamageDealtEvent dev, int raw, bool expectApply)
    {
        var installed = new Dictionary<int, int>();
        var perEvent = new Dictionary<int, ReplacementEntry>();
        foreach (var c in eng.Log.OfType<ReplacementCreatedEvent>().Where(e => e.Effect.SourceDefId == defId))
        {
            installed[c.Effect.Id] = c.Effect.InsteadAmount;
            if (c.Effect.PreventAll || c.Effect.ControllerIndex < 0) perEvent[c.Effect.Id] = c.Effect;
        }
        var rem = new Dictionary<int, int>(installed);
        int windowTotal = 0, windowCount = 0, perEventCap = 0, perEventCount = 0;
        bool perEventAll = false;
        foreach (var a in eng.Log.OfType<ReplacementAppliedEvent>().Where(a => a.Kind == "preventDamage" && installed.ContainsKey(a.ReplacementId)))
        {
            if (perEvent.TryGetValue(a.ReplacementId, out var pe))
            {
                if (a.NewRemaining != null) throw new Exception($"replacement #{a.ReplacementId} (a static ability's prevention) was counted down (615.10)");
                if (eng.Log.OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == a.ReplacementId && e.Reason == "shield exhausted"))
                    throw new Exception($"replacement #{a.ReplacementId} (a static ability's prevention) was exhausted (615.10)");
                if (a.TargetEventSeq != dev.Seq) continue;
                windowCount++; perEventCount++;
                if (pe.PreventAll) perEventAll = true; else perEventCap += pe.InsteadAmount;
                continue;
            }
            int prev = rem[a.ReplacementId];
            if (a.NewRemaining == null) throw new Exception("preventDamage application states no remaining shield");
            int took = prev - a.NewRemaining.Value;
            if (took <= 0) throw new Exception($"replacement #{a.ReplacementId} prevented nothing");
            rem[a.ReplacementId] = a.NewRemaining.Value;
            if (a.TargetEventSeq == dev.Seq)
            {
                windowTotal += took;
                windowCount++;
                if (a.NewRemaining.Value == 0
                    && !eng.Log.Skip(mark).OfType<ReplacementRetiredEvent>().Any(e => e.EffectId == a.ReplacementId))
                    throw new Exception($"exhausted shield #{a.ReplacementId} never retired");
            }
        }
        if (expectApply && windowCount == 0) throw new Exception("no preventDamage application logged");
        if (!expectApply && windowCount > 0) throw new Exception("preventDamage applied while closed/expired");
        int prevented = raw - dev.Amount;
        if (prevented < 0) throw new Exception($"dealt {dev.Amount} exceeds raw {raw}");
        if (expectApply && prevented <= 0 && raw > 0)
            throw new Exception("prevention changed nothing (shield did not apply)");
        int byPerEvent = prevented - windowTotal; // what the uncounted (615.10 / "all") applications prevented
        if (perEventCount == 0 && byPerEvent != 0) throw new Exception($"prevented fold {windowTotal} != raw-dealt {prevented}");
        if (perEventCount > 0 && (byPerEvent < perEventCount || (!perEventAll && byPerEvent > perEventCap)))
            throw new Exception($"static prevention fold {byPerEvent} outside [{perEventCount}, {(perEventAll ? "all" : perEventCap.ToString())}] (raw {raw}, dealt {dev.Amount}, shields {windowTotal})");
        if (perEventAll && dev.Amount != 0) throw new Exception($"prevent-all applied but {dev.Amount} damage was dealt");
    }

    /// <summary>0.3.45 (C4 review, Torbran): addDamage (614.1a). A vanilla creature of the replacement's source colours, controlled by
    /// the side `replaces.source.controller` names, attacks the side the instead target names, unblocked; the combat damage it deals
    /// is its power plus the amount when the replacement applies, its power alone when it doesn't.</summary>
    private static void ProbeAddDamage(CardDatabase db, GameEngine eng, CardDefinition def, ReplacementDef r, int mark, bool expectApply)
    {
        var want = r.Source?.Colors.IsDefault == false ? r.Source.Colors.ToList() : new List<string>();
        // The attacker is the opponent deck's Grizzly Bears (castable in every probe
        // game), handed to the source's side by a test-only setController effect when
        // the source must be the probed card's controller's, and given the source's
        // colours, when the replacement names any, by a test-only changeColors effect
        // (layer 2 and layer 5; both logged, so replay holds).
        const string atkId = "grizzly";
        int owner = r.Source?.Controller == "opponent" ? 1 : 0;
        int defender = r.InsteadTarget == "eachOpponent" || r.Scope == "each" ? 1 - owner : owner;
        if (defender == owner) throw new Exception($"addDamage probe: target '{r.InsteadTarget}' with scope '{r.Scope}' not driven");
        int attacker = TestHelpers.SetupCreature(eng, 1, atkId);
        if (owner == 0)
            eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, attacker, atkId, "setController", 0, 0, "", "indefinite", null, false, seq,
                Origin: "resolution", AffectedIds: ImmutableArray.Create(attacker), ControllerPlayer: 0, CreatedTurn: eng.State.TurnNumber));
        if (want.Count > 0)
            eng.TestCreateEffect((id, seq) => new ContinuousEffectEntry(id, attacker, atkId, "changeColors", 0, 0, "", "indefinite", null, false, seq,
                Origin: "resolution", AffectedIds: ImmutableArray.Create(attacker), Colors: want.ToImmutableArray(), CreatedTurn: eng.State.TurnNumber));
        int power = EffectHooks.FullPower(eng.State.Objects[attacker], eng.State, db);
        int m = eng.Log.Count;
        DeclareSingleAttack(eng, owner, attacker, defender);
        TestHelpers.FinishCombat(eng);
        TestHelpers.ResolveAll(eng);
        var dev = eng.Log.Skip(m).OfType<DamageDealtEvent>().FirstOrDefault(d => d.SourceObjectId == attacker && d.RecipientPlayerIndex == defender && d.IsCombat)
            ?? throw new Exception("addDamage probe: no combat damage to the defender");
        int expect = power + (expectApply ? r.InsteadAmount : 0);
        if (dev.Amount != expect) throw new Exception($"addDamage probe: {dev.Amount} damage, expected {expect} ({atkId}, power {power})");
    }

    private static void DeclareSingleAttack(GameEngine eng, int attackerOwner, int attackerId, int defender)
    {
        // Fresh attackers have summoning sickness: ramp two turns first (SetupCreature
        // ends the same turn the attacker entered; blocking needs no such wait,
        // and untap steps along the way also untap a previously-attacking source).
        if (eng.State.Objects.TryGetValue(attackerId, out var ao) && ao.EnteredTurnNumber == eng.State.TurnNumber)
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
        var dar = TestHelpers.PassToDeclare(eng, attackerOwner);
        if (!dar.LegalAttackers.Any(o => o.CreatureId == attackerId))
            throw new Exception("attacker cannot attack (tapped/sick/illegal)");
        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, attackerOwner,
            ImmutableArray.Create(new AttackAssignment(attackerId, defender))));
        if (!r.Ok) throw new Exception("attack declaration: " + r.Rejection?.Reason);
    }

    /// <summary>Dies/zoneChange probe via Murder. skip: no move, victim stays.
    /// moveZone: the logged move lands in the destination (exile/hand/
    /// graveyard/library-top-or-bottom). Self scope murders the source itself.</summary>
    private static void ProbeZoneReplace(GameEngine eng, int sourceId, ReplacementDef r, int mark, bool expectApply)
    {
        bool selfVictim = r.Scope == "self";
        int victim = selfVictim ? sourceId : TestHelpers.SetupCreature(eng, 0, "grizzly");
        if (r.ReplacesEvent == "zoneChange")
        {
            bool matches = (r.FromZone == null || r.FromZone == "battlefield")
                && (r.ToZone == null || r.ToZone == "graveyard");
            if (!matches)
            {
                if (expectApply) throw new Exception("zoneChange filters exclude the smoke event (battlefield->graveyard); no probe available");
                return;
            }
        }
        OpponentMurders(eng, victim);
        var moves = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Where(m => m.OldObjectId == victim).ToList();
        if (r.InsteadNode == "skip")
        {
            if (expectApply)
            {
                if (moves.Count != 0) throw new Exception("skipped death still moved zones");
                if (!eng.State.Battlefield.Contains(victim)) throw new Exception("skipped victim left the battlefield");
                if (!eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(a => a.Kind == "skip"))
                    throw new Exception("no skip application logged");
            }
            else
            {
                if (!moves.Any(m => m.NewObject.Zone == Zone.Graveyard))
                    throw new Exception("death did not go to the graveyard after close/expiry");
            }
        }
        else // moveZone
        {
            string dest = r.InsteadDestination ?? "";
            Zone want = dest switch
            {
                "exile" => Zone.Exile,
                "hand" => Zone.Hand,
                "graveyard" => Zone.Graveyard,
                "battlefield" => Zone.Battlefield,
                "librarytop" or "librarybottom" => Zone.Library,
                _ => throw new Exception($"unknown instead destination '{dest}'"),
            };
            if (expectApply)
            {
                if (moves.Count == 0) throw new Exception("replaced death logged no move");
                var mv = moves[^1];
                if (mv.NewObject.Zone != want)
                    throw new Exception($"victim zone {mv.NewObject.Zone} != instead {dest}");
                if (want == Zone.Library && dest == "librarytop"
                    && eng.State.Players[mv.NewObject.OwnerIndex].Library[0] != mv.NewObject.Id)
                    throw new Exception("libraryTop did not land on top");
                if (want == Zone.Library && dest == "librarybottom"
                    && eng.State.Players[mv.NewObject.OwnerIndex].Library[^1] != mv.NewObject.Id)
                    throw new Exception("libraryBottom did not land on bottom");
                if (!eng.Log.Skip(mark).OfType<ReplacementAppliedEvent>().Any(a => a.Kind == "moveZone"))
                    throw new Exception("no moveZone application logged");
                if (r.ReplacesEvent == "dies" && moves.Any(m => m.NewObject.Zone == Zone.Graveyard))
                    throw new Exception("dies replacement still sent the victim to the graveyard");
            }
            else
            {
                if (!moves.Any(m => m.NewObject.Zone == Zone.Graveyard))
                    throw new Exception("death did not go to the graveyard after close/expiry");
            }
        }
    }

    private static void OpponentMurders(GameEngine eng, int victim)
    {
        TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
        TestHelpers.GoToMainFor(eng, 1);
        EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
        int m = TestHelpers.HandCardOf(eng, 1, "murder");
        if (m < 0) throw new Exception("opponent never drew Murder");
        TestHelpers.Cast(eng, 1, m, victim);
        TestHelpers.ResolveAll(eng);
    }

    /// <summary>Static driver (layers slice): every static on the card is a
    /// layer-mapped node. Proves creation (one entry per static), per-node live
    /// reads on a second copy (P/T, keywords, abilities, controller, types,
    /// colors), and per-duration behavior: untilEndOfTurn expires in cleanup,
    /// whileSourceRemains retires with its source, asLongAs-controls gates on
    /// the named permanent. Test cards are designed single-purpose so each
    /// spot check is meaningful.</summary>
    private static string ValidateStaticPump(CardDatabase db, GameEngine eng, CardDefinition def, int sourceId)
    {
        var all = def.Statics ?? Enumerable.Empty<StaticDef>().ToList();
        // 0.3.37 (A2): a graveyard static (113.6b, Anger) makes no entry while its card is on the battlefield; it is checked
        // after the source dies (ValidateGraveyardStatics).
        var statics = all.Where(s => s.Zone != "graveyard").ToList();
        // Satisfy asLongAs-controls clauses first (data-driven, like intervening-if).
        foreach (var s in statics)
        {
            if (s.Duration == "asLongAs" && s.WhileControlsDef != null
                && !eng.State.Battlefield.Any(id => eng.State.Objects.TryGetValue(id, out var oo)
                    && oo.DefinitionId == s.WhileControlsDef && oo.ControllerIndex == 0))
                SetupNamed(eng, db, 0, s.WhileControlsDef);
        }
        var gateIds = SatisfyGateSelectors(eng, db, def); // 0.3.37 (A2): v0.25 `while` controls-a-selector gates
        bool sourceAlive = eng.State.Battlefield.Contains(sourceId);
        // 0.3.37 (A2, Konda): count the statics that made an entry, not the creation events (a gated entry is created once per
        // static; a recreated or duplicate event must not inflate the count, and a keyword ability is never a static).
        var created = eng.Log.OfType<ContinuousCreatedEvent>()
            .Where(e => e.Effect.SourceObjectId == sourceId).ToList();
        int madeEntries = statics.Count(st => created.Any(c => c.Effect.Node == st.Node && c.Effect.Duration == st.Duration));
        if (sourceAlive && madeEntries != statics.Count)
            throw new Exception($"continuous effects created for {madeEntries} of {statics.Count} statics ({created.Count} events)");
        if (!sourceAlive && created.Count == 0 && statics.Count > 0)
            throw new Exception("source died but no continuous effect was ever created");
        string note = $"; statics ok ({created.Count} created)";
        if (statics.Any(s => s.Duration == "untilEndOfTurn"))
        {
            int t0 = eng.State.TurnNumber;
            TestHelpers.PassUntil(eng, e => e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1
                && e.Pending is PriorityActionRequest, 1200);
            TestHelpers.ResolveAll(eng);
            var expiredIds = eng.Log.OfType<ContinuousExpiredEvent>().Select(e => e.EffectId).ToHashSet();
            foreach (var c in created.Where(c => c.Effect.Duration == "untilEndOfTurn"))
                if (!expiredIds.Contains(c.Effect.Id))
                    throw new Exception($"until-end-of-turn effect #{c.Effect.Id} never expired in cleanup");
            note += "; untilEndOfTurn expired";
            return note;
        }
        // Buddy = a second copy of the source (same controller). 0.3.31 (ruling 767b7d2, compiler finding 2: Kongming): a second
        // copy of a legendary card dies to the legend rule (704.5j), so a legendary card's buddy is a plain creature you control.
        bool legendary = def.IsLegendary;
        int buddy = SetupPaid(eng, 0, legendary ? "grizzly" : def.Id);
        if (legendary) note += "; buddy: a grizzly (legendary)";
        // 0.3.42 (§8, Goldspan): a selector-affected grant (grantAffected) is checked on a helper of the selector's subtypes, and
        // must not apply to the plain buddy.
        if (CheckCardHelpers.AffectedSubtypes(def) != null)
        {
            int ab = SetupPaid(eng, 0, CheckCardHelpers.AffectedId(def));
            foreach (var s in statics.Where(CheckCardHelpers.AffectsTokensOrAttached)) AssertTokenOrAttached(db, eng, def, s, ab);
            statics = statics.Where(s => !CheckCardHelpers.AffectsTokensOrAttached(s)).ToList();
            var sel = statics.Where(s => s.Target != null && s.Target.StartsWith("{", StringComparison.Ordinal)).ToList();
            bool Inside(ContinuousEffectEntry e, int o) => !TestF3Ablation && Selectors.Matches(EffectHooks.ParseSelectorCached(e.Target), Amounts.FullCandidate(eng.State.Objects[o], eng.State, db),
                new SelectorContext(e.SourceObjectId, EffectHooks.DerivedController(eng.State.Objects[e.SourceObjectId], eng.State, db)));
            int outsider = AffectsItsOwnCopy(def) ? SetupPaid(eng, 0, OutsiderFor(def)) : -1;
            foreach (var e in eng.State.ContinuousEffects.Where(e => e.SourceDefId == def.Id && sel.Any(s => s.Node == e.Node && s.Target == e.Target)))
            {
                if (EffectHooks.ParseSelectorCached(e.Target).State is { IsDefaultOrEmpty: false } status) // D97 (110.5): not before the helper is tapped (untapped), then at once
                {
                    foreach (bool on in new[] { status[0] != "tapped", status[0] == "tapped" })
                    {
                        eng.TestFact(new ObjectTappedEvent(0, ab, on), keepQuestion: true);
                        if (EffectHooks.EntryAppliesTo(e, eng.State.Objects[ab], eng.State, db) != (on == (status[0] == "tapped"))) throw new Exception($"live: entry #{e.Id} ({e.Node}) doesn't follow the helper's status");
                    }
                }
                if (!EffectHooks.EntryAppliesTo(e, eng.State.Objects[ab], eng.State, db)) throw new Exception($"live: entry #{e.Id} ({e.Node}) does not apply to its affected helper");
// 0.3.53 (E7a, F3): a second copy of a Dwarf lord is itself an "other Dwarf you control": the selector says who is in, and
                // the check of who must stay out moves to a plain creature then.
                foreach (var o in new[] { buddy, outsider })
                    if (o >= 0 && e.SourceObjectId != o && !Inside(e, o) && EffectHooks.EntryAppliesTo(e, eng.State.Objects[o], eng.State, db)) throw new Exception($"live: entry #{e.Id} ({e.Node}) applies to a buddy outside its selector");
            }
            statics = statics.Except(sel).ToList();
            note += "; affected helper ok";
        }
        AssertStaticsLive(db, eng, def, statics, buddy, "live", sourceId);
        note += $"; live ok";
        if (statics.Any(s => s.Duration == "whileSourceRemains"))
        {
            // Murder the first source (if the dies-driver already did, reuse that).
            if (eng.State.Battlefield.Contains(sourceId))
            {
                TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
                TestHelpers.GoToMainFor(eng, 1);
                EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
                int m = TestHelpers.HandCardOf(eng, 1, "murder");
                if (m < 0) throw new Exception("opponent never drew Murder");
                TestHelpers.Cast(eng, 1, m, sourceId);
                TestHelpers.ResolveAll(eng);
            }
            if (eng.State.Battlefield.Contains(sourceId)) throw new Exception("source survived Murder");
            var retired = eng.Log.OfType<ContinuousRetiredEvent>().Select(e => e.EffectId).ToHashSet();
            foreach (var c in created)
                if (!retired.Contains(c.Effect.Id))
                    throw new Exception($"effect #{c.Effect.Id} never retired when its source left");
            if (!eng.State.Battlefield.Contains(buddy))
                throw new Exception("buddy died with the source (should survive its own Murder)");
            AssertStaticsLive(db, eng, def, statics.Where(s => s.Duration != "whileSourceRemains").ToList(), buddy, "retired", sourceId);
            note += "; whileSourceRemains retired";
        }
        var gate = statics.FirstOrDefault(s => s.Duration == "asLongAs" && s.WhileControlsDef != null);
        if (gate != null)
        {
            // Remove the named permanent (opponent Murders it): the read-time gate closes.
            int victim = eng.State.Battlefield.FirstOrDefault(id => eng.State.Objects.TryGetValue(id, out var vo)
                && vo.DefinitionId == gate.WhileControlsDef && vo.ControllerIndex == 0);
            if (victim == 0) throw new Exception("named while permanent missing");
            TestHelpers.DrawUntilHas(eng, 1, "murder", 1);
            TestHelpers.GoToMainFor(eng, 1);
            EnsureMana(eng, 1, new ManaCost(0, 0, 2, 0, 0, 0, 1));
            int m = TestHelpers.HandCardOf(eng, 1, "murder");
            if (m < 0) throw new Exception("opponent never drew Murder");
            TestHelpers.Cast(eng, 1, m, victim);
            TestHelpers.ResolveAll(eng);
            AssertStaticsLive(db, eng, def, statics.Where(s => s != gate).ToList(), buddy, "gate-closed", sourceId);
            note += "; asLongAs gate closed";
        }
        // 0.3.37 (A2, Spider-Girl): a v0.25 gate (`while` controls-a-selector, or turn) closes, and its statics stop applying.
        note += CloseSelectorGates(db, eng, def, statics, buddy, sourceId, gateIds);
        return note;
    }

    /// <summary>0.3.38 (§7.1, R-5): checker ablations: GateBasic stocks and plays no gate basic (Sejiri Merfolk then fails its
    /// self-static check, as at 0.3.37).</summary>
    internal enum B3CheckerAblation { None, GateBasic }
    internal static B3CheckerAblation TestB3GateBasicAblation { get; set; }

    /// <summary>0.3.38 (§7.1): player 0 controls a <paramref name="basic"/> (drawn, then played as the turn's land drop; passes
    /// turns until a drop is free). Nothing happens if one is already on the battlefield.</summary>
    private static void PlayBasic(GameEngine eng, string basic, int player = 0)
    {
        bool Have() => eng.State.Battlefield.Any(id => eng.State.Objects[id].DefinitionId.Equals(basic, StringComparison.OrdinalIgnoreCase)
            && EffectHooks.DerivedController(eng.State.Objects[id], eng.State, eng.Cards) == player);
        if (Have()) return;
        TestHelpers.DrawUntilHas(eng, player, basic, 1);
        for (int turn = 0; turn < 6 && !Have(); turn++)
        {
            TestHelpers.GoToMainFor(eng, player, eng.State.TurnNumber + (turn == 0 ? 0 : 1));
            int hid = TestHelpers.HandCardOf(eng, player, basic);
            if (hid < 0) throw new Exception($"gate basic {basic} not in hand");
            if (eng.Pending is PriorityActionRequest pr && pr.Available.Any(a => a.Type == PriorityActionType.PlayLand && a.CardObjectId == hid))
            { TestHelpers.PlayLand(eng, player, hid); break; }
            TestHelpers.PassUntil(eng, e => e.State.ActivePlayer != player);
        }
        if (!Have()) throw new Exception($"gate basic {basic} never played");
    }

    /// <summary>0.3.37 (A2): put a helper permanent that meets each `while` controls-selector gate onto the battlefield (a
    /// basic land the deck stocks, or a synthesized helper creature, CheckCardHelpers). Returns the helper ids by static.</summary>
    private static Dictionary<StaticDef, int> SatisfyGateSelectors(GameEngine eng, CardDatabase db, CardDefinition def)
    {
        var ids = new Dictionary<StaticDef, int>(ReferenceEqualityComparer.Instance);
        var bySelector = new Dictionary<string, int>(StringComparer.Ordinal); // one helper per distinct selector
        int i = 0;
        foreach (var (st, sel) in CheckCardHelpers.GateSelectors(def))
        {
            int idx = i++;
            if (st.Zone == "graveyard") continue;
            if (CheckCardHelpers.BasicFor(sel) is string basic) // a basic land: put one onto the battlefield by a land drop (0.3.38, §7.1)
            {
                if (TestB3GateBasicAblation == B3CheckerAblation.None) PlayBasic(eng, basic);
                continue;
            }
            string key = sel.GetRawText();
            if (!bySelector.TryGetValue(key, out int helper))
            {
                string hid = CheckCardHelpers.GateId(def, idx);
                helper = SetupNamed(eng, db, 0, hid);
                using (var gd = System.Text.Json.JsonDocument.Parse(st.WhileCond!)) // E9a row 3: "three or more": the other helpers
                    if (gd.RootElement.TryGetProperty("atLeast", out var gn)) for (int k = 1; k < gn.GetInt32(); k++) SetupNamed(eng, db, 0, hid);
                bySelector[key] = helper;
            }
            ids[st] = helper;
        }
        return ids;
    }

    /// <summary>0.3.37 (A2): close each v0.25 gate and check its statics stop applying: a helper-met gate by Murdering the helper,
    /// a `turn: you` gate by passing to the opponent's turn. Other statics keep their live reads.</summary>
    private static string CloseSelectorGates(CardDatabase db, GameEngine eng, CardDefinition def, List<StaticDef> statics, int buddy, int sourceId,
        Dictionary<StaticDef, int> gateIds)
    {
        string note = "";
        foreach (var helper in gateIds.Values.Distinct().ToList())
        {
            if (!eng.State.Battlefield.Contains(helper)) continue;
            OpponentMurders(eng, helper);
            if (eng.State.Battlefield.Contains(helper)) throw new Exception("gate helper survived Murder");
            // E8a (carried F4): the second copy of the card can itself be "another Dwarf you control": every other permanent that meets
            // the gate goes too. Found by the selector, never by asking whether the gate holds, so an ignored gate still fails below.
            int src = eng.State.Battlefield.Contains(sourceId) ? sourceId : buddy;
            var buddyWas = eng.State.Objects.GetValueOrDefault(buddy);
            foreach (var cond in gateIds.Where(kv => kv.Value == helper).Select(kv => kv.Key.WhileCond).OfType<string>().Distinct().ToList())
                foreach (var id in GateHolders(eng, db, cond, src))
                {
                    OpponentMurders(eng, id);
                    if (eng.State.Battlefield.Contains(id)) throw new Exception($"#{id}, which also meets the gate, survived Murder");
                    note += "; another permanent meeting the gate removed";
                }
            foreach (var st in gateIds.Where(kv => kv.Value == helper).Select(kv => kv.Key))
                AssertStaticNotLive(db, eng, def, st, buddy, sourceId, "gate-closed", buddyWas);
            note += "; while gate closed";
        }
        var turnGated = statics.Where(s => s.WhileCond != null && s.WhileCond.Contains("\"turn\"") && s.WhileCond.Contains("\"you\"")).ToList();
        if (turnGated.Count > 0 && eng.State.Battlefield.Contains(buddy))
        {
            TestHelpers.GoToMainFor(eng, 1);
            foreach (var st in turnGated) AssertStaticNotLive(db, eng, def, st, buddy, sourceId, "opponent's turn");
            note += "; turn gate closed";
        }
        return note;
    }

    private static List<int> GateHolders(GameEngine eng, CardDatabase db, string cond, int src)
    {
        using var d = System.Text.Json.JsonDocument.Parse(cond);
        if (!d.RootElement.TryGetProperty("condition", out var c) || c.GetString() != "controls" || !d.RootElement.TryGetProperty("selector", out var sel)) return new();
        var s = Selectors.Parse(sel);
        return eng.State.Battlefield.Where(id => id != src && eng.State.Objects[id].ControllerIndex == 0
            && Selectors.Matches(s, Amounts.FullCandidate(eng.State.Objects[id], eng.State, db), new SelectorContext(src, 0))).ToList();
    }

    /// <summary>E8a row 3 (613.4c): the entry applies to a creature that is a token with an Equipment attached (as far as its selector asks
    /// for each), and to neither a nontoken nor an unattached one: read on copies of the state, nothing is played.</summary>
    private static void AssertTokenOrAttached(CardDatabase db, GameEngine eng, CardDefinition def, StaticDef s, int ab)
    {
        var sel = EffectHooks.ParseSelectorCached(s.Target);
        foreach (var e in eng.State.ContinuousEffects.Where(e => e.SourceDefId == def.Id && e.Node == s.Node && e.Target == s.Target))
        {
            bool Applies(bool token, bool attached)
            {
                var st = eng.State; var o = st.Objects[ab] with { IsToken = token };
                st = st with { Objects = st.Objects.SetItem(ab, o) };
                if (attached)
                {
                    int nid = st.NextObjectId;
                    var eq = new GameObject(nid, CheckCardHelpers.AttachmentId, 1, 1, Zone.Battlefield) { AttachedTo = new Target(TargetType.Permanent, ab) };
                    st = st with { Objects = st.Objects.SetItem(nid, eq), Battlefield = st.Battlefield.Add(nid), NextObjectId = nid + 1 };
                }
                return EffectHooks.EntryAppliesTo(e, o, st, db);
            }
            bool tokenOk = sel.Token ?? true;
            if (!Applies(tokenOk, true)) throw new Exception($"live: entry #{e.Id} ({e.Node}) does not apply to an equipped {(tokenOk ? "token" : "nontoken")}");
            if (sel.Token != null && Applies(!tokenOk, true)) throw new Exception($"live: entry #{e.Id} ({e.Node}) ignores `token`");
            if (sel.AttachedBy != null && Applies(tokenOk, false)) throw new Exception($"live: entry #{e.Id} ({e.Node}) applies with nothing attached");
        }
    }

    private static void AssertStaticNotLive(CardDatabase db, GameEngine eng, CardDefinition def, StaticDef s, int buddy, int sourceId, string phase, GameObject? buddyWas = null)
    {
        int subject = s.Target == "self" ? sourceId : buddy;
        if (!eng.State.Objects.TryGetValue(subject, out var so) || so.Zone != Zone.Battlefield)
        {
            if (subject != buddy || buddyWas == null) return;
            so = buddyWas; // the buddy left with the gate: asked of it as it was
        }
        foreach (var e in eng.State.ContinuousEffects.Where(e => e.SourceDefId == def.Id && e.Node == s.Node && e.Duration == s.Duration))
            if (EffectHooks.EntryAppliesTo(e, so, eng.State, db))
                throw new Exception($"{phase}: entry #{e.Id} ({s.Node}) still applies with its gate closed");
    }

    /// <summary>0.3.37 (A2, Anger): a graveyard static, after its card is put into its owner's graveyard: it applies to the buddy
    /// while its gate holds (113.6b, INT-22).</summary>
    private static string ValidateGraveyardStatics(CardDatabase db, GameEngine eng, CardDefinition def, int sourceId)
    {
        var gy = (def.Statics ?? new List<StaticDef>()).Where(s => s.Zone == "graveyard").ToList();
        if (gy.Count == 0) return "";
        if (eng.State.Battlefield.Contains(sourceId)) OpponentMurders(eng, sourceId);
        if (!eng.State.Players[0].Graveyard.Any(g => eng.State.Objects[g].DefinitionId == def.Id)) throw new Exception("card never reached its owner's graveyard");
        int buddy = SetupPaid(eng, 0, "grizzly");
        var bo = eng.State.Objects[buddy];
        var card = eng.State.Objects[eng.State.Players[0].Graveyard.First(g => eng.State.Objects[g].DefinitionId == def.Id)];
        foreach (var s in gy)
        {
            bool holds = s.WhileCond == null || EffectHooks.StaticConditionHolds(s.WhileCond, card, 0, eng.State, db, inPass: false);
            var entries = eng.State.ContinuousEffects.Where(e => e.SourceDefId == def.Id && e.Node == s.Node).ToList();
            if (entries.Count == 0) throw new Exception($"graveyard: no entry for static {s.Node}");
            bool applies = entries.Any(e => EffectHooks.EntryAppliesTo(e, bo, eng.State, db));
            if (applies != holds) throw new Exception($"graveyard: static {s.Node} applies={applies} but its gate holds={holds}");
            if (holds && s.Node == "grantKeyword" && !EffectHooks.EffectiveKeywords(bo, eng.State, db).Contains(s.Keyword!))
                throw new Exception($"graveyard: grantKeyword {s.Keyword} missing on a creature you control");
        }
        return "; graveyard statics ok";
    }

    /// <summary>TEST-ONLY ablation (review d654818 F1): the stored numbers only (0 for a computed amount), as 0.3.54 summed them.</summary>
    internal static bool TestStoredAmountsOnly;
    /// <summary>What one 7c entry gives one object: a computed amount ("+1/+0 for each creature you control") is read now (611.3a).</summary>
    private static (int P, int T) EntryDelta(ContinuousEffectEntry e, GameObject obj, GameEngine eng, CardDatabase db)
        => e.Amounts == null || TestStoredAmountsOnly ? (e.Power, e.Toughness)
            : (EffectHooks.StaticAmount(e, "power", e.Power, obj, eng.State, db), EffectHooks.StaticAmount(e, "toughness", e.Toughness, obj, eng.State, db));

    /// <summary>0.3.37 (A2): self statics apply to their own source (each live entry from it applies to it; granted keywords
    /// show). P/T is checked by the source's 7c sum.</summary>
    private static void AssertSelfStaticsLive(CardDatabase db, GameEngine eng, CardDefinition def, List<StaticDef> statics, int sourceId, string phase)
    {
        var so = eng.State.Objects[sourceId];
        foreach (var s in statics)
        {
            var entries = eng.State.ContinuousEffects.Where(e => e.SourceObjectId == sourceId && e.Node == s.Node && e.Duration == s.Duration).ToList();
            if (entries.Count == 0) throw new Exception($"{phase}: no live entry for self static {s.Node}/{s.Duration}");
            if (!entries.Any(e => EffectHooks.EntryAppliesTo(e, so, eng.State, db)))
                throw new Exception($"{phase}: self static {s.Node} does not apply to its own source");
            if (s.Node == "grantKeyword" && !EffectHooks.EffectiveKeywords(so, eng.State, db).Contains(s.Keyword!))
                throw new Exception($"{phase}: self grantKeyword {s.Keyword} missing on the source");
        }
        if (statics.Any(s => s.Node is "modifyPT") && !(def.Statics ?? new List<StaticDef>()).Any(s => s.Node is "definePT" or "setPT"))
        {
            int expP = 0, expT = 0;
            foreach (var e in eng.State.ContinuousEffects.Where(e => e.Node is "pump" or "modifyPT"))
                if (EffectHooks.EntryAppliesTo(e, so, eng.State, db)) { var (dp, dt) = EntryDelta(e, so, eng, db); expP += dp; expT += dt; }
            int counters = so.PlusOneCounters;
            if (EffectHooks.FullPower(so, eng.State, db) != (def.Power ?? 0) + expP + counters
                || EffectHooks.FullToughness(so, eng.State, db) != (def.Toughness ?? 0) + expT + counters)
                throw new Exception($"{phase}: 7c delta +{expP}/+{expT} not reflected on the source");
        }
    }

    /// <summary>Per-node live assertions on the buddy copy: every static's real
    /// entry must currently apply to the buddy, and the derived read must show
    /// the node's effect. Called on the full set, after retirement (retired
    /// durations excluded), and after gate-close (gated static excluded).</summary>
    private static void AssertStaticsLive(CardDatabase db, GameEngine eng, CardDefinition def, List<StaticDef> statics, int buddy, string phase, int sourceId = -1)
    {
        // 0.3.37 (A2): a static that affects only its own object (`affected` self, Konda) is checked on its source while the
        // source is on the battlefield; the buddy keeps every other static's checks.
        var selfStatics = statics.Where(s => s.Target == "self").ToList();
        statics = statics.Where(s => s.Target != "self").ToList();
        if (selfStatics.Count > 0 && sourceId > 0 && eng.State.Battlefield.Contains(sourceId))
            AssertSelfStaticsLive(db, eng, def, selfStatics, sourceId, phase);
        if (statics.Count == 0) return;
        var bo = eng.State.Objects[buddy];
        var bdef = db.Get(bo.DefinitionId); // the buddy's printed P/T (a copy of the card, or a grizzly for a legendary card)
        foreach (var s in statics)
        {
            var entries = eng.State.ContinuousEffects
                .Where(e => e.SourceDefId == def.Id && e.Node == s.Node && e.Duration == s.Duration).ToList();
            if (entries.Count == 0)
                throw new Exception($"{phase}: no live entry for static {s.Node}/{s.Duration}");
            foreach (var e in entries.Where(e => e.SourceObjectId != buddy))
                if (!EffectHooks.EntryAppliesTo(e, bo, eng.State, db))
                    throw new Exception($"{phase}: entry #{e.Id} ({s.Node}) does not apply to the buddy");
        }
        // 7c exactness (pump/modifyPT with no define/set on the card): the live
        // delta must equal the sum of applicable entry deltas (durations-era check,
        // now summed over entries so multi-source boards agree).
        if (statics.Any(s => s.Node is "pump" or "modifyPT") && !statics.Any(s => s.Node is "definePT" or "setPT"))
        {
            int expP = 0, expT = 0;
            foreach (var e in eng.State.ContinuousEffects.Where(e => e.Node is "pump" or "modifyPT"))
                if (EffectHooks.EntryAppliesTo(e, bo, eng.State, db)) { var (dp, dt) = EntryDelta(e, bo, eng, db); expP += dp; expT += dt; }
            if (EffectHooks.FullPower(bo, eng.State, db) != (bdef.Power ?? 0) + expP
                || EffectHooks.FullToughness(bo, eng.State, db) != (bdef.Toughness ?? 0) + expT)
                throw new Exception($"{phase}: 7c delta +{expP}/+{expT} not reflected on the buddy");
        }
        // No P/T statics at all (e.g. after retirement/gate-close): baseline P/T.
        if (!statics.Any(s => s.Node is "pump" or "modifyPT" or "definePT" or "setPT"))
        {
            if (EffectHooks.FullPower(bo, eng.State, db) != (bdef.Power ?? 0) + bo.PlusOneCounters // the card's own trigger may have put a counter on it
                || EffectHooks.FullToughness(bo, eng.State, db) != (bdef.Toughness ?? 0) + bo.PlusOneCounters)
                throw new Exception($"{phase}: buddy P/T not back at baseline");
        }
        // Spot checks per node kind.
        var kws = EffectHooks.EffectiveKeywords(bo, eng.State, db);
        foreach (var s in statics.Where(s => s.Node == "grantKeyword"))
            if (!kws.Contains(s.Keyword!))
                throw new Exception($"{phase}: grantKeyword {s.Keyword} missing on the buddy");
        foreach (var s in statics.Where(s => s.Node == "removeKeyword"))
            if (kws.Contains(s.Keyword!))
                throw new Exception($"{phase}: removeKeyword {s.Keyword} still present on the buddy");
        if (statics.Any(s => s.Node == "removeAllAbilities"))
        {
            // Tiebreak-aware (layers close-out): same-application grants
            // survive their own card's removal, so the expected live set is
            // exactly this card's grantKeyword set — not empty. A pure
            // stripper (no grants) still expects the empty set.
            var survivors = new HashSet<string>(
                statics.Where(s => s.Node == "grantKeyword").Select(s => s.Keyword!),
                StringComparer.OrdinalIgnoreCase);
            if (!survivors.SetEquals(kws))
                throw new Exception($"{phase}: removeAllAbilities left [{string.Join(",", kws)}], want same-application grants [{string.Join(",", survivors)}]");
            if (EffectHooks.EffectiveTriggers(bo, eng.State, db).Count != 0)
                throw new Exception($"{phase}: removeAllAbilities left triggers on the buddy");
            if (EffectHooks.EffectiveProduces(bo, eng.State, db) != null)
                throw new Exception($"{phase}: removeAllAbilities left a mana ability on the buddy");
            if (EffectHooks.WardPayment(bo, eng.State, db) != null)
                throw new Exception($"{phase}: removeAllAbilities left ward on the buddy");
        }
        var singles = statics.Where(s => s.Node is "definePT" or "setPT").ToList();
        if (singles.Count == 1 && !statics.Any(s => s.Node is "pump" or "modifyPT"))
        {
            var only = singles[0];
            if (EffectHooks.FullPower(bo, eng.State, db) != only.Power
                || EffectHooks.FullToughness(bo, eng.State, db) != only.Toughness)
                throw new Exception($"{phase}: {only.Node} P/T != {only.Power}/{only.Toughness}");
        }
        foreach (var s in statics.Where(s => s.Node == "setController"))
        {
            int want = s.Player == "you" ? 0 : 1;
            if (EffectHooks.DerivedController(bo, eng.State, db) != want)
                throw new Exception($"{phase}: setController buddy controller != {want}");
        }
        foreach (var s in statics.Where(s => s.Node == "changeTypes"))
        {
            var (bt, bs) = EffectHooks.DerivedTypes(bo, eng.State, db);
            foreach (var t in s.AddTypes ?? Enumerable.Empty<string>())
                if (!bt.Contains(t)) throw new Exception($"{phase}: changeTypes missing added type {t}");
            foreach (var t in s.RemoveTypes ?? Enumerable.Empty<string>())
                if (bt.Contains(t)) throw new Exception($"{phase}: changeTypes still has removed type {t}");
            foreach (var t in s.AddSubtypes ?? Enumerable.Empty<string>())
                if (!bs.Contains(t)) throw new Exception($"{phase}: changeTypes missing added subtype {t}");
            foreach (var t in s.RemoveSubtypes ?? Enumerable.Empty<string>())
                if (bs.Contains(t)) throw new Exception($"{phase}: changeTypes still has removed subtype {t}");
        }
        if (statics.Any(s => s.Node == "changeColors"))
        {
            var want = statics.First(s => s.Node == "changeColors").Colors ?? new List<string>();
            var got = EffectHooks.EffectiveColors(bo, eng.State, db);
            if (!got.SequenceEqual(want))
                throw new Exception($"{phase}: changeColors [{string.Join(",", got)}] != [{string.Join(",", want)}]");
        }
    }

    /// <summary>Put a named permanent onto the battlefield under the player's
    /// control, ramping until its exact cost is payable (colors included).</summary>
    /// <summary>E8a rows 1-2 (702.195a, 611.3a): before the enduring story none of the gated statics applies; two artifacts later (three with
    /// the storied legendary card itself) its controller has the story, the opponent doesn't, and an attackCost is charged.</summary>
    private static string OpenStory(GameEngine eng, CardDatabase db, CardDefinition def, int sourceId)
    {
        if (!CheckCardHelpers.NeedsStory(def)) return "";
        if (eng.State.Players[0].HasEnduringStory) throw new Exception("enduring story before three artifacts, Sagas or legendary permanents");
        var gated = (def.Statics ?? new List<StaticDef>()).Where(s => s.WhileCond?.Contains("enduringStory", StringComparison.Ordinal) == true).ToList();
        // E10: asked of every permanent, not of the source alone (a bonus may only affect others), with a creature beside it.
        if (gated.Count > 0 && eng.State.Players[0].Library.Concat(eng.State.Players[0].Hand).Any(id => eng.State.Objects[id].DefinitionId == "grizzly")) SetupNamed(eng, db, 0, "grizzly");
        int[] Affected(StaticDef s) => eng.State.ContinuousEffects.Where(e => e.SourceDefId == def.Id && e.Node == s.Node && e.Duration == s.Duration)
            .SelectMany(e => eng.State.Battlefield.Where(x => EffectHooks.EntryAppliesTo(e, eng.State.Objects[x], eng.State, db))).Distinct().ToArray();
        foreach (var s in gated)
            if (Affected(s) is { Length: > 0 } early) throw new Exception($"before the story: {s.Node} already applies to {eng.State.Objects[early[0]].DefinitionId} with its gate closed");
        bool tax = def.RuleStatics?.Any(r => r.Node == "attackCost") == true;
        if (tax && !eng.AttackCostOf(0).IsZero) throw new Exception("attackCost charged before the enduring story");
        bool storied = def.Keywords?.Contains(Keywords.Storied) == true && def.IsLegendary;
        for (int i = 0; i < 2 && storied; i++) SetupNamed(eng, db, 0, CheckCardHelpers.StoryId);
        if (!storied) eng.TestGiveStory(0); // the card reads a story it can't give itself
        if (!eng.State.Players[0].HasEnduringStory || eng.State.Players[1].HasEnduringStory) throw new Exception("enduring story: expected the controller alone to have it (702.195a)");
        if (tax && eng.AttackCostOf(0).IsZero) throw new Exception("attackCost not charged with the enduring story");
        string untested = string.Concat(gated.Where(s => Affected(s).Length == 0).Select(s => $"; {s.Node} affects no permanent here, its gate is not tested"));
        // E8a row 10: with the story, the card's own triggered abilities (if it is one of the permanents it names) trigger an additional time.
        foreach (var rs in (def.RuleStatics ?? new List<RuleStaticDef>()).Where(r => r.Node == "extraTrigger"))
            if (Selectors.Matches(EffectHooks.ParseSelectorCached(rs.Affected!), Amounts.FullCandidate(eng.State.Objects[sourceId], eng.State, db), new SelectorContext(sourceId, 0))
                && EffectHooks.ExtraTriggers(sourceId, eng.State, db) < 1) throw new Exception("extraTrigger: no additional trigger with the enduring story (603.2d)");
        return "; enduring story ok" + untested;
    }

    private static int SetupNamed(GameEngine eng, CardDatabase db, int player, string defId)
    {
        TestHelpers.DrawUntilHas(eng, player, defId, 1);
        var cost = Total(eng, player, db.Get(defId));
        EnsureMana(eng, player, cost);
        int hid = TestHelpers.HandCardOf(eng, player, defId);
        if (hid < 0) throw new Exception($"never drew {defId}");
        var before = new HashSet<int>(eng.State.Battlefield);
        if (!CanCastAnyTime(db.Get(defId))) SorceryTime(eng, player); // 0.3.38 (307.1)
        TestHelpers.Cast(eng, player, hid);
        TestHelpers.ResolveAll(eng);
        foreach (var id in eng.State.Battlefield)
            if (!before.Contains(id) && eng.State.Objects[id].DefinitionId == defId
                && eng.State.Objects[id].ControllerIndex == player) return id;
        throw new Exception($"{defId} did not enter.");
    }

    private static string SmokeSpell(CardDatabase db, CardDefinition def, string? expectRaw)
    {
        var eng = FreshMine(db, def, 3001);
        TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
        if (def.Effect == CardEffect.DestroyAll)
        {
            int victim = TestHelpers.SetupCreature(eng, 1, "grizzly");
            TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
            EnsureMana(eng, 0, Total(eng, 0, def));
            int hid0 = TestHelpers.HandCardOf(eng, 0, def.Id);
            TestHelpers.Cast(eng, 0, hid0);
            TestHelpers.ResolveAll(eng);
            if (eng.State.Battlefield.Contains(victim)) throw new Exception("victim survived destroy-all");
            // No creature may remain (lands and other permanents are unaffected).
            foreach (int id in eng.State.Battlefield)
            {
                if (!eng.State.Objects.TryGetValue(id, out var oo)) continue;
                CardDefinition od;
                try { od = db.Get(oo.DefinitionId); } catch { continue; }
                if (od.IsCreature) throw new Exception("a creature survived destroy-all");
            }
            if (!eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.MassDestroy))
                throw new Exception("no MassDestroy resolution in log");
            if (!eng.Log.OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == victim && m.CauseStackId != null
                && m.FromZone == Zone.Battlefield && m.NewObject.Zone == Zone.Graveyard))
                throw new Exception("no caused destroy move for the victim");
        }
        else if (def.Effect == CardEffect.Search && def.Search is SearchSpec ss)
        {
            // I (0.3.16): cast, answer the search deterministically (the first eligible cards, TestHelpers.SearchBot), resolve.
            EnsureMana(eng, 0, Total(eng, 0, def));
            int hid0 = TestHelpers.HandCardOf(eng, 0, def.Id);
            TestHelpers.Cast(eng, 0, hid0);
            var cast = eng.Log.OfType<SpellCastEvent>().LastOrDefault(e => e.DefinitionId == def.Id) ?? throw new Exception("no cast of the search spell");
            int seq0 = eng.Log.Count;
            TestHelpers.ResolveAll(eng);
            if (!eng.Log.OfType<SpellResolvedEvent>().Any(e => e.StackId == cast.StackId)) throw new Exception("no SpellResolvedEvent for the search spell");
            var after = eng.Log.Skip(seq0).ToList();
            if (ss.Shuffle != "none" && !after.OfType<LibraryShuffledEvent>().Any(e => e.PlayerIndex == 0)) throw new Exception("the search's shuffle was not logged");
            if (after.OfType<ObjectMovedZoneEvent>().Any(m => m.Reason == "search" && m.FromZone != Zone.Library)) throw new Exception("a search moved a card from outside the library");
        }
        else if (def.Effect == CardEffect.GrantKeyword)
        {
            // G1 (Concerted Care's shape): the target is a creature you control (the colorless helper, G2); it must gain every keyword.
            var eng2 = NewGame(db, LandDeck(def.Cost, 16).Concat(TestHelpers.Deck((def.Id, 4), (EquipHelper, 4))).ToList(), 3002, CommandersFor(def));
            TestHelpers.KeepAllMulligans(eng2);
            TestHelpers.AdvanceRamping(eng2, 7);
            int mine = TestHelpers.SetupCreature(eng2, 0, EquipHelper);
            TestHelpers.DrawUntilHas(eng2, 0, def.Id, 1);
            EnsureMana(eng2, 0, def.Cost ?? ManaCost.Zero);
            TestHelpers.Cast(eng2, 0, TestHelpers.HandCardOf(eng2, 0, def.Id), mine);
            TestHelpers.ResolveAll(eng2);
            foreach (var kw in def.GrantedKeywords ?? new List<string>())
                if (!EffectHooks.HasKeyword(eng2.State.Objects[mine], kw, eng2.State, db)) throw new Exception($"the target did not gain {kw}");
            Validate(eng2);
            eng = eng2;
        }
        else if (def.Effect == CardEffect.Pump)
        {
            // 0.3.35 (ruling deb93ed-card-pool): "target creature gets +N/+M until end of turn" on a creature you control.
            var eng2 = NewGame(db, LandDeck(def.Cost, 16).Concat(TestHelpers.Deck((def.Id, 4), (EquipHelper, 4))).ToList(), 3003, CommandersFor(def));
            TestHelpers.KeepAllMulligans(eng2);
            TestHelpers.AdvanceRamping(eng2, 7);
            int mine = TestHelpers.SetupCreature(eng2, 0, EquipHelper);
            int p0 = EffectHooks.FullPower(eng2.State.Objects[mine], eng2.State, db), t0 = EffectHooks.FullToughness(eng2.State.Objects[mine], eng2.State, db);
            TestHelpers.DrawUntilHas(eng2, 0, def.Id, 1);
            EnsureMana(eng2, 0, def.Cost ?? ManaCost.Zero);
            TestHelpers.Cast(eng2, 0, TestHelpers.HandCardOf(eng2, 0, def.Id), mine);
            TestHelpers.ResolveAll(eng2);
            if (eng2.State.Objects.TryGetValue(mine, out var mo) && mo.Zone == Zone.Battlefield
                && (EffectHooks.FullPower(mo, eng2.State, db) != p0 + def.SpellPumpPower || EffectHooks.FullToughness(mo, eng2.State, db) != t0 + def.SpellPumpToughness))
                throw new Exception("the target did not get the pump");
            Validate(eng2);
            eng = eng2;
        }
        else if (def.Effect == CardEffect.DestroyTargetCreature)
        {
            // 0.3.52 (E6c): "destroy target artifact / enchantment" gets a helper permanent of that type on the opponent's side (115.1).
            if (CheckCardHelpers.NeedsTargetHelper(def))
            {
                string th = CheckCardHelpers.TargetHelperId(def.TargetType);
                eng = NewGame(db, LandDeck(def.Cost, 16).Concat(TestHelpers.Deck((def.Id, 4))).ToList(), 3005, CommandersFor(def),
                    OppDeck.Concat(TestHelpers.Deck((th, 4))).ToList());
                TestHelpers.KeepAllMulligans(eng);
            }
            int victim = TestHelpers.SetupCreature(eng, 1, CheckCardHelpers.NeedsTargetHelper(def) ? CheckCardHelpers.TargetHelperId(def.TargetType) : "grizzly");
            TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
            EnsureMana(eng, 0, Total(eng, 0, def));
            int hid = TestHelpers.HandCardOf(eng, 0, def.Id);
            TestHelpers.Cast(eng, 0, hid, victim);
            TestHelpers.ResolveAll(eng);
            if (eng.State.Battlefield.Contains(victim)) throw new Exception("victim survived destroy spell");
            if (!eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == (def.SpellEffects != null ? SpellOutcome.AbilityEffects : SpellOutcome.Destroy))) // 0.3.48: a list resolves through the runner
                throw new Exception("no Destroy resolution in log");
        }
        else if (def.TargetType == "card" && def.SpellEffects is { Length: 2 } two && two[1].Effect == CardEffect.CopyPermanent)
        {
            // D119 (115.1): "exile target card from a graveyard. Create a token that's a copy of it": a creature card waits in each graveyard.
            eng = NewGame(db, LandDeck(def.Cost, 16).Concat(TestHelpers.Deck((def.Id, 4), (EquipHelper, 4))).ToList(), 3006, CommandersFor(def), OppDeck);
            TestHelpers.KeepAllMulligans(eng);
            TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
            foreach (int p in new[] { 0, 1 })
                eng.TestMoveObject(eng.State.Objects.Values.Where(o => o.OwnerIndex == p && o.DefinitionId == (p == 0 ? EquipHelper : "grizzly") && o.Zone is Zone.Hand or Zone.Library).Min(o => o.Id), Zone.Graveyard);
            EnsureMana(eng, 0, Total(eng, 0, def));
            TestHelpers.Cast(eng, 0, TestHelpers.HandCardOf(eng, 0, def.Id));
            int seq1 = eng.Log.Count;
            TestHelpers.ResolveAll(eng);
            var after = eng.Log.Skip(seq1).ToList();
            var gone = after.OfType<ObjectMovedZoneEvent>().FirstOrDefault(m => m.FromZone == Zone.Graveyard && m.NewObject.Zone == Zone.Exile) ?? throw new Exception("the target card was not exiled");
            if (!eng.State.Battlefield.Any(x => eng.State.Objects[x] is { IsToken: true, ControllerIndex: 0 } t && t.DefinitionId == gone.NewObject.DefinitionId)) throw new Exception("no token copy of the exiled card");
        }
        else if (def.Effect == CardEffect.CounterTargetSpell)
        {
            // Opponent casts first (announce + pay only, so it stays on the stack),
            // then the candidate counters it.
            TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
            TestHelpers.DrawUntilHas(eng, 1, "grizzly", 1);
            TestHelpers.GoToMainFor(eng, 1);
            TestHelpers.PlayLandThenTapAll(eng, 1);
            int g = TestHelpers.HandCardOf(eng, 1, "grizzly");
            if (g < 0) throw new Exception("opponent never drew grizzly");
            TestHelpers.Cast(eng, 1, g); // stays on the stack
            int stackId = eng.State.Stack[^1].StackId;
            TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
            TestHelpers.TapAllLands(eng, 0);
            if (def.Cost is { } cc && !eng.State.Players[0].Mana.CanPay(cc)) // 0.3.91 (Fervent Denial): its lands aren't all out on the opponent's turn; the counter is what is tried here
            {
                foreach (var col in new[] { ManaColor.White, ManaColor.Blue, ManaColor.Black, ManaColor.Red, ManaColor.Green }) eng.TestFact(new ManaAddedEvent(0, 0, col, 6));
                TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
            }
            int hid = TestHelpers.HandCardOf(eng, 0, def.Id);
            TestHelpers.Cast(eng, 0, hid, stackId);
            TestHelpers.ResolveAll(eng);
            if (!eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Counter))
                throw new Exception("no Counter resolution in log");
            if (eng.State.Battlefield.Any(id => eng.State.Objects[id].DefinitionId == "grizzly"))
                throw new Exception("countered spell entered the battlefield");
        }
        else
        {
            EnsureMana(eng, 0, Total(eng, 0, def));
            TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
            EnsureMana(eng, 0, Total(eng, 0, def));
            int hid = TestHelpers.HandCardOf(eng, 0, def.Id);
            int handBefore = eng.State.Players[0].Hand.Length;
            int lifeBefore = eng.State.Players[0].Life;
            int oppLifeBefore = eng.State.Players[1].Life;
            if (def.Effect == CardEffect.DamageAny && def.TargetsRequired > 0 && def.TargetType is "player" or "opponent" or "any")
            {
                // Targeted player damage (targetPlayer/targetOpponent, or the player
                // arm of targetAny): the chosen player takes the damage (120.3a).
                TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
                EnsureMana(eng, 0, Total(eng, 0, def));
                hid = TestHelpers.HandCardOf(eng, 0, def.Id);
                TestHelpers.Cast(eng, 0, hid, 1);
                int amt = ExpectedAmount(eng, def, null); // 0.3.27: a computed amount, read on the state just before resolution
                TestHelpers.ResolveAll(eng);
                int want = oppLifeBefore - amt;
                if (eng.State.Players[1].Life != want)
                    throw new Exception($"player 1 life {eng.State.Players[1].Life} != {want} after targeted damage");
                var devp = eng.Log.OfType<DamageDealtEvent>().FirstOrDefault(d => d.RecipientPlayerIndex == 1 && !d.IsCombat);
                if (amt > 0)
                {
                    if (devp == null) throw new Exception("no non-combat DamageDealtEvent for player 1");
                    if (devp.Amount != amt) throw new Exception($"damage amount {devp.Amount} != {amt}");
                    if (devp.CauseStackId == null) throw new Exception("spell damage states no cause stack");
                }
                else if (devp != null && devp.Amount > 0) throw new Exception($"damage amount {devp.Amount} != 0");
            }
            else if (def.Effect == CardEffect.DamageAny && def.TargetsRequired > 0)
            {
                int victim = TestHelpers.SetupCreature(eng, 1, "grizzly");
                TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
                EnsureMana(eng, 0, Total(eng, 0, def));
                hid = TestHelpers.HandCardOf(eng, 0, def.Id);
                TestHelpers.Cast(eng, 0, hid, victim);
                int amt = ExpectedAmount(eng, def, victim); // 0.3.27
                TestHelpers.ResolveAll(eng);
                var dev = eng.Log.OfType<DamageDealtEvent>().FirstOrDefault(d => d.RecipientObjectId == victim && !d.IsCombat);
                if (amt > 0)
                {
                    if (dev == null) throw new Exception("no non-combat DamageDealtEvent for the victim");
                    if (dev.Amount != amt) throw new Exception($"damage amount {dev.Amount} != {amt}");
                    if (dev.CauseStackId == null) throw new Exception("spell damage states no cause stack");
                }
                else if (dev != null && dev.Amount > 0) throw new Exception($"damage amount {dev.Amount} != 0");
            }
            else if (def.Effect == CardEffect.DamageAny)
            {
                TestHelpers.Cast(eng, 0, hid);
                int amt = ExpectedAmount(eng, def, null); // 0.3.27
                TestHelpers.ResolveAll(eng);
                foreach (int p in FixedSet(def.EffectTargetPlayer, 0))
                {
                    int want = LifeSnapshot(p, lifeBefore, oppLifeBefore) - amt;
                    if (eng.State.Players[p].Life != want)
                        throw new Exception($"player {p} life {eng.State.Players[p].Life} != {want} after fixed damage");
                    if (amt > 0 && !eng.Log.OfType<DamageDealtEvent>().Any(d => d.RecipientPlayerIndex == p && !d.IsCombat && d.Amount == amt))
                        throw new Exception($"no non-combat DamageDealtEvent for player {p}");
                }
            }
            else if (def.Effect == CardEffect.LoseLife && def.TargetsRequired > 0)
            {
                // Targeted player life loss (targetPlayer/targetOpponent): that
                // player loses the life; life loss is never damage (119.3).
                TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
                EnsureMana(eng, 0, Total(eng, 0, def));
                hid = TestHelpers.HandCardOf(eng, 0, def.Id);
                TestHelpers.Cast(eng, 0, hid, 1);
                int amtt = ExpectedAmount(eng, def, null); // 0.3.27
                TestHelpers.ResolveAll(eng);
                var castt = eng.Log.OfType<SpellCastEvent>().FirstOrDefault(e => e.DefinitionId == def.Id);
                int wantt = oppLifeBefore - amtt;
                if (eng.State.Players[1].Life != wantt)
                    throw new Exception($"player 1 life {eng.State.Players[1].Life} != {wantt} after targeted life loss");
                if (castt != null && eng.Log.OfType<DamageDealtEvent>().Any(d => d.CauseStackId == castt.StackId))
                    throw new Exception("life loss logged damage (119.3: life loss is not damage)");
            }
            else if (def.Effect == CardEffect.LoseLife)
            {
                TestHelpers.Cast(eng, 0, hid);
                int amt = ExpectedAmount(eng, def, null); // 0.3.27
                TestHelpers.ResolveAll(eng);
                var cast = eng.Log.OfType<SpellCastEvent>().FirstOrDefault(e => e.DefinitionId == def.Id);
                foreach (int p in FixedSet(def.EffectTargetPlayer, 0))
                {
                    int want = LifeSnapshot(p, lifeBefore, oppLifeBefore) - amt;
                    if (eng.State.Players[p].Life != want)
                        throw new Exception($"player {p} life {eng.State.Players[p].Life} != {want} after life loss");
                }
                if (cast != null && eng.Log.OfType<DamageDealtEvent>().Any(d => d.CauseStackId == cast.StackId))
                    throw new Exception("life loss logged damage (119.3: life loss is not damage)");
            }
            else if (def.Effect == CardEffect.CreateToken)
            {
                TestHelpers.Cast(eng, 0, hid);
                int amt = ExpectedAmount(eng, def, null); // 0.3.27
                TestHelpers.ResolveAll(eng);
                if (def.TokenId == null) throw new Exception("createToken spell states no token id");
                var toks = eng.State.Battlefield
                    .Where(id => eng.State.Objects[id].DefinitionId == def.TokenId && eng.State.Objects[id].ControllerIndex == 0)
                    .ToList();
                if (toks.Count != amt)
                    throw new Exception($"token count {toks.Count} != {amt}");
                if (amt > 0 && !eng.Log.OfType<TokenCreatedEvent>().Any(e => e.Token.DefinitionId == def.TokenId))
                    throw new Exception("no TokenCreatedEvent in log");
            }
            else if (def.Effect == CardEffect.AddCounters)
            {
                // Opponent's deck carries grizzlies; a +1/+1 counter is legal on any creature.
                int mine = TestHelpers.SetupCreature(eng, 1, "grizzly");
                TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
                EnsureMana(eng, 0, Total(eng, 0, def));
                hid = TestHelpers.HandCardOf(eng, 0, def.Id);
                TestHelpers.Cast(eng, 0, hid, mine);
                int amt = ExpectedAmount(eng, def, mine); // 0.3.27
                TestHelpers.ResolveAll(eng);
                if (!eng.State.Objects.TryGetValue(mine, out var mo) || mo.PlusOneCounters != amt)
                    throw new Exception($"counter count {mo?.PlusOneCounters} != {amt}");
                if (amt > 0 && !eng.Log.OfType<CounterChangedEvent>().Any(e => e.ObjectId == mine && e.NewPlusOneCounters == amt))
                    throw new Exception("no CounterChangedEvent for the target");
            }
            else if (def.Effect == CardEffect.MoveZoneTo && def.TargetType == "creatureYouControl" && def.SpellEffects is { } blink)
            {
                // 0.3.49 (v0.33, D84): a blink of a creature you control: it leaves, and comes back as a new object (400.7) now, or a
                // delayed trigger waits for the next end step.
                eng = NewGame(db, LandDeck(def.Cost, 16).Concat(TestHelpers.Deck((def.Id, 4), (EquipHelper, 4))).ToList(), 3004, CommandersFor(def));
                TestHelpers.KeepAllMulligans(eng);
                TestHelpers.AdvanceRamping(eng, 7);
                int mine = TestHelpers.SetupCreature(eng, 0, EquipHelper);
                TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
                EnsureMana(eng, 0, def.Cost ?? ManaCost.Zero);
                hid = TestHelpers.HandCardOf(eng, 0, def.Id);
                TestHelpers.Cast(eng, 0, hid, mine);
                TestHelpers.ResolveAll(eng);
                var exiled = eng.Log.OfType<ObjectMovedZoneEvent>().FirstOrDefault(m => m.OldObjectId == mine && m.NewObject.Zone == Zone.Exile)
                    ?? throw new Exception("the blinked creature was not exiled");
                bool delayed = blink.Any(x => x.DelayUntil != null);
                bool back = eng.Log.OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == exiled.NewObject.Id && m.NewObject.Zone == Zone.Battlefield);
                if (!delayed && !back) throw new Exception("the blinked card did not return");
                if (delayed && (back || eng.State.DelayedTriggers.IsEmpty)) throw new Exception("the delayed return is not waiting");
            }
            else if (def.Effect == CardEffect.MoveZoneTo)
            {
                int victim = TestHelpers.SetupCreature(eng, 1, "grizzly");
                TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
                EnsureMana(eng, 0, Total(eng, 0, def));
                hid = TestHelpers.HandCardOf(eng, 0, def.Id);
                TestHelpers.Cast(eng, 0, hid, victim);
                TestHelpers.ResolveAll(eng);
                var dest = def.MoveDestination ?? Zone.Graveyard;
                bool gone = !eng.State.Objects.TryGetValue(victim, out var vo) || vo.Zone != Zone.Battlefield || !eng.State.Battlefield.Contains(victim);
                if (dest != Zone.Battlefield && !gone) throw new Exception("victim still on the battlefield");
                var moved = eng.Log.OfType<ObjectMovedZoneEvent>().FirstOrDefault(m => m.OldObjectId == victim && m.CauseStackId != null);
                if (moved == null) throw new Exception("no caused zone move for the victim");
                if (moved.NewObject.Zone != dest) throw new Exception($"victim zone {moved.NewObject.Zone} != {dest}");
                if (dest == Zone.Library && def.MoveToLibraryTop && eng.State.Players[moved.NewObject.OwnerIndex].Library[0] != moved.NewObject.Id)
                    throw new Exception("libraryTop did not land on top");
                if (!eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == (def.SpellEffects != null ? SpellOutcome.AbilityEffects : SpellOutcome.ZoneChange))) // 0.3.46: an effect list resolves through the runner
                    throw new Exception("no ZoneChange resolution in log");
            }
            else if (def.Effect == CardEffect.CopyPermanent)
        {
            if (!def.IsCreature)
            {
                // Copy-token: a fresh token enters as the copy (TokenCreatedEvent,
                // no zone move for the token); the source spell resolves to the
                // graveyard with a CopyToken outcome.
                int tmodel = TestHelpers.SetupCreature(eng, 1, "grizzly");
                TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
                EnsureMana(eng, 0, Total(eng, 0, def));
                hid = TestHelpers.HandCardOf(eng, 0, def.Id);
                int tmark = eng.Log.Count;
                TestHelpers.Cast(eng, 0, hid, tmodel);
                TestHelpers.ResolveAll(eng);
                var tev = eng.Log.Skip(tmark).OfType<TokenCreatedEvent>().FirstOrDefault();
                if (tev == null) throw new Exception("no TokenCreatedEvent for the copy-token");
                if (tev.Token.ControllerIndex != 0) throw new Exception("token controller is not the caster");
                var tcopy = eng.Log.Skip(tmark).OfType<CopiedEvent>()
                    .FirstOrDefault(c => c.Entry.ObjectId == tev.Token.Id);
                if (tcopy == null) throw new Exception("no CopiedEvent for the copy-token");
                if (!tcopy.Entry.CopiedDefId.Equals("grizzly", StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"token copied {tcopy.Entry.CopiedDefId}, not the grizzly");
                var teo = eng.State.Objects[tev.Token.Id];
                var tmodelDef = db.Get("grizzly");
                if (EffectHooks.FullPower(teo, eng.State, db) != tmodelDef.Power
                    || EffectHooks.FullToughness(teo, eng.State, db) != tmodelDef.Toughness)
                    throw new Exception("token P/T != model printed P/T");
                if (!eng.State.Battlefield.Contains(tev.Token.Id)) throw new Exception("token not on the battlefield");
                if (!eng.Log.Skip(tmark).OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.CopyToken))
                    throw new Exception("no CopyToken resolution in log");
                Validate(eng);
                return "smoke scenario completed; state valid" + EvaluateSpellExpect(eng, def, expectRaw);
            }
            // Clone: enters as a copy of the model (printed P/T, no copy entry
            // of its own beyond the new one).
            int model = TestHelpers.SetupCreature(eng, 1, "grizzly");
            TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
            EnsureMana(eng, 0, Total(eng, 0, def));
            hid = TestHelpers.HandCardOf(eng, 0, def.Id);
            int mark = eng.Log.Count;
            TestHelpers.Cast(eng, 0, hid, model);
            TestHelpers.ResolveAll(eng);
            var entered = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>()
                .FirstOrDefault(m => m.FromZone == Zone.Stack && m.NewObject.Zone == Zone.Battlefield
                    && m.NewObject.DefinitionId == def.Id);
            if (entered == null) throw new Exception("clone never entered the battlefield");
            var copy = eng.Log.Skip(mark).OfType<CopiedEvent>()
                .FirstOrDefault(c => c.Entry.ObjectId == entered.NewObject.Id);
            if (copy == null) throw new Exception("no CopiedEvent for the clone");
            if (!copy.Entry.CopiedDefId.Equals("grizzly", StringComparison.OrdinalIgnoreCase))
                throw new Exception($"clone copied {copy.Entry.CopiedDefId}, not the grizzly");
            var eo = eng.State.Objects[entered.NewObject.Id];
            var modelDef = db.Get("grizzly");
            if (EffectHooks.FullPower(eo, eng.State, db) != modelDef.Power
                || EffectHooks.FullToughness(eo, eng.State, db) != modelDef.Toughness)
                throw new Exception("clone P/T != model printed P/T");
            if (!eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.EnterBattlefield))
                throw new Exception("no EnterBattlefield resolution in log");
        }
        else if (def.Effect == CardEffect.CopySpell)
        {
            // Twincast on the opponent's bear spell: the copy resolves first
            // (my bear), then the original (their bear). The copy is never cast.
            TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
            TestHelpers.DrawUntilHas(eng, 1, "grizzly", 1);
            // The shared smoke prologue tapped my lands for the (now stale)
            // mana snapshot; refresh them via an untap before the opponent
            // casts (their cast puts a live spell on the stack, after which
            // no phase jump is possible). +2 turns always passes one of mine.
            TestHelpers.AdvanceRamping(eng, eng.State.TurnNumber + 2);
            TestHelpers.GoToMainFor(eng, 1);
            TestHelpers.PlayLandThenTapAll(eng, 1);
            int g = TestHelpers.HandCardOf(eng, 1, "grizzly");
            if (g < 0) throw new Exception("opponent never drew grizzly");
            TestHelpers.Cast(eng, 1, g); // stays on the stack
            int stackId = eng.State.Stack[^1].StackId;
            TestHelpers.PassUntil(eng, e => e.Pending is PriorityActionRequest pr && pr.PlayerIndex == 0);
            TestHelpers.TapAllLands(eng, 0);
            hid = TestHelpers.HandCardOf(eng, 0, def.Id);
            int mark = eng.Log.Count;
            TestHelpers.Cast(eng, 0, hid, stackId);
            TestHelpers.ResolveAll(eng);
            var copied = eng.Log.Skip(mark).OfType<SpellCopiedEvent>().FirstOrDefault(e => e.SourceStackId == stackId);
            if (copied == null) throw new Exception("no SpellCopiedEvent for the copied bear spell");
            // 707.10a: a copy never moves to a non-battlefield zone (a copy of
            // a permanent spell still enters the battlefield as that permanent).
            if (eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().Any(m => m.OldObjectId == copied.Copy.Id && m.NewObject.Zone != Zone.Battlefield))
                throw new Exception("spell copy moved to a non-battlefield zone instead of ceasing to exist");
            if (!eng.Log.Skip(mark).OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.Copy))
                throw new Exception("no Copy resolution in log");
            if (eng.Log.OfType<SpellCastEvent>().Count(e => e.DefinitionId == "grizzly") != 1)
                throw new Exception("spell copy was cast (copies are never cast)");
            var mine = eng.State.Battlefield
                .Where(id => eng.State.Objects[id].DefinitionId == "grizzly" && eng.State.Objects[id].ControllerIndex == 0)
                .ToList();
            if (mine.Count != 1) throw new Exception($"expected my copied bear, found {mine.Count}");
            if (eng.State.CopyEffects.Any(e => e.ObjectId == mine[0]))
                throw new Exception("spell copy wrongly carries a CopyEntry (it IS the spell)");
        }
        else if (def.Effect == CardEffect.DrawCards)
            {
                TestHelpers.Cast(eng, 0, hid);
                int amt = ExpectedAmount(eng, def, null); // 0.3.27
                TestHelpers.ResolveAll(eng);
                int paid = def.SpellDiscardCount; // 0.3.48: cards discarded as the spell's additional cost (601.2h)
                // 0.3.52 (E6c): a list that starts with draw ("draw two cards, then discard two cards", Careful Study) also draws and discards
                // in its later effects (121.1, 701.9a): the hand's net change is the sum, not the first draw alone.
                if (def.SpellEffects is { } dl && (TestE6cAblation & 2) == 0)
                    foreach (var le in dl.Skip(1))
                        amt += le.Effect == CardEffect.DrawCards ? le.Value : le.Effect == CardEffect.Discard ? -le.Value : 0;
                if (eng.State.Players[0].Hand.Length != handBefore - 1 - paid + amt)
                    throw new Exception($"draw count mismatch (hand {eng.State.Players[0].Hand.Length}, want {handBefore - 1 - paid + amt})");
            }
            else if (def.Effect == CardEffect.GainLife)
            {
                TestHelpers.Cast(eng, 0, hid);
                int amt = ExpectedAmount(eng, def, null); // 0.3.27
                TestHelpers.ResolveAll(eng);
                if (eng.State.Players[0].Life != lifeBefore + amt)
                    throw new Exception($"life gain mismatch (life {eng.State.Players[0].Life}, want {lifeBefore + amt})");
            }
            else if (def.Effect == CardEffect.None && def.Replacements?.Count > 0)
            {
                // Pure shield spell (0.2.12): resolves, instantiates its
                // controller-anchored entries, then logs SpellResolved.
                TestHelpers.Cast(eng, 0, hid);
                TestHelpers.ResolveAll(eng);
                var cast = eng.Log.OfType<SpellCastEvent>().FirstOrDefault(e => e.DefinitionId == def.Id);
                if (cast == null) throw new Exception("no cast of the shield spell in the log");
                if (!eng.Log.OfType<ReplacementCreatedEvent>().Any(e => e.Effect.SourceObjectId == cast.StackObjectId))
                    throw new Exception("shield spell created no replacement entry");
                if (!eng.Log.OfType<SpellResolvedEvent>().Any(e => e.StackId == cast.StackId))
                    throw new Exception("no SpellResolvedEvent for the shield spell");
            }
            else if (def.Effect == CardEffect.CantCast) // 0.3.42 (§4): Silence; each opponent alive at resolution can't cast this turn
            {
                TestHelpers.Cast(eng, 0, hid);
                TestHelpers.ResolveAll(eng);
                foreach (var p in eng.State.Players)
                    if (p.IsAlive && p.CantCastThisTurn != (p.Index != 0))
                        throw new Exception($"cantCast: seat {p.Index} {(p.CantCastThisTurn ? "can't" : "can")} cast after the spell");
            }
            else if (def.Effect == CardEffect.EffectList && StackCopies.IsWord(def.TargetType)) return StackSmoke(db, def, null) + EvaluateSpellExpect(eng, def, expectRaw); // D116
            else if (def.Effect == CardEffect.EffectList && def.SpellEffects != null)
            {
                // 0.3.51 (v0.35, E6b): a list spell targeted by its word (or untargeted, a group): cast on a creature of mine, resolved
                // through the runner.
                eng = NewGame(db, LandDeck(def.Cost, 16).Concat(TestHelpers.Deck((def.Id, 4), (EquipHelper, 4))).ToList(), 3004, CommandersFor(def));
                TestHelpers.KeepAllMulligans(eng);
                TestHelpers.AdvanceRamping(eng, 7);
                int mine = TestHelpers.SetupCreature(eng, 0, EquipHelper);
                TestHelpers.DrawUntilHas(eng, 0, def.Id, 1);
                EnsureMana(eng, 0, def.Cost ?? ManaCost.Zero);
                hid = TestHelpers.HandCardOf(eng, 0, def.Id);
                if (def.NeedsTargets) TestHelpers.Cast(eng, 0, hid, mine); else TestHelpers.Cast(eng, 0, hid);
                TestHelpers.ResolveAll(eng);
                if (!eng.Log.OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.AbilityEffects))
                    throw new Exception("the list spell did not resolve through the runner");
                if (def.SpellEffects.Value.Where(x => x.Effect == CardEffect.AdditionalLand && x.If == null).Sum(x => x.Value) is int xl && eng.State.Players[0].ExtraLandsThisTurn < xl) // E8a row 8 (305.2)
                    throw new Exception($"additionalLand: {eng.State.Players[0].ExtraLandsThisTurn} extra land plays after the spell, not {xl}");
            }
            else throw new Exception($"spell effect {def.Effect} has no smoke driver");
        }
        Validate(eng);
        return "smoke scenario completed; state valid" + EvaluateSpellExpect(eng, def, expectRaw);
    }

    /// <summary>D116: the card's target is on the stack. An ability is activated in response to a trigger of mine (its copy is put on the stack and both resolve); a spell is cast in response to a
    /// removal spell of mine pointed at one of two creatures (its list resolves, and the state is valid whatever was rolled).</summary>
    private static string StackSmoke(CardDatabase db, CardDefinition def, int? ability)
    {
        var probes = DslLoader.LoadFromJson("{\"schemaVersion\":\"0.46\",\"cards\":[{\"id\":\"check_enters\",\"oracleId\":\"check_enters\",\"name\":\"Check Enters\",\"manaCost\":\"{0}\",\"types\":[\"Creature\"],\"power\":1,\"toughness\":1,\"abilities\":[{\"kind\":\"triggered\",\"trigger\":{\"on\":\"entersBattlefield\",\"source\":{\"self\":true}},\"effects\":[{\"node\":\"gainLife\",\"amount\":3,\"target\":{\"controller\":\"you\",\"of\":\"player\"}}]}]},"
            + "{\"id\":\"check_kill\",\"oracleId\":\"check_kill\",\"name\":\"Check Kill\",\"manaCost\":\"{0}\",\"types\":[\"Instant\"],\"spell\":{\"targets\":\"targetCreature\",\"effects\":[{\"node\":\"destroy\",\"target\":{\"mode\":\"target\",\"of\":\"permanent\",\"types\":[\"Creature\"]}}]}},"
            + "{\"id\":\"plateau\",\"oracleId\":\"plateau\",\"name\":\"Plateau\",\"types\":[\"Land\"],\"subtypes\":[\"Mountain\",\"Plains\"]}" + "]}").All.ToList(); // the land BoardOn fills its decks with
        var all = new CardDatabase(db.All.Concat(probes.Where(d => !db.TryGet(d.Id, out _))));
        const string enters = "check_enters", kill = "check_kill";
        var eng = WardTests.BoardOn(all, 3116, new[] { 0, 0 }, (ability is int ? new[] { (0, def.Id) } : new[] { (0, enters), (1, enters) }).Concat(LandDeck(ability is int ? null : def.Cost, 8).Select(l => (0, l))).ToArray(), new[] { enters, kill, def.Id });
        TestHelpers.ResolveAll(eng);
        CombatCards.Rested(eng); // no summoning sickness, untapped
        int life = eng.State.Players[0].Life, log = eng.Log.Count;
        TestHelpers.Cast(eng, 0, WardTests.Put(eng, 0, ability is int ? enters : kill, Zone.Hand), ability is int ? null : WardTests.One(eng, enters, 1));
        if (ability is int idx)
        {
            CombatCards.OnStack(eng, enters);
            TestHelpers.PassUntil(eng, e => e.State.Stack.Any(i => i.Kind == StackItemKind.TriggeredAbility) && e.Pending is PriorityActionRequest { PlayerIndex: 0 });
            int of = eng.State.Stack[^1].StackId;
            TestHelpers.TapAllLands(eng, 0);
            var r = ActivatedAbilityTests.Act(eng, 0, WardTests.One(eng, def.Id, 0), idx, target: of);
            if (!r.Ok) throw new Exception("activation: " + r.Rejection?.Reason);
            TestHelpers.ResolveAll(eng);
            if (eng.Log.Skip(log).OfType<AbilityCopiedEvent>().Count() != 1) throw new Exception("the triggered ability was not copied once");
            if (eng.State.Players[0].Life != life + 6) throw new Exception($"the ability and its copy gain 3 each: life {life} to {eng.State.Players[0].Life}");
        }
        else
        {
            int of = eng.State.Stack[^1].StackId, hid = WardTests.Put(eng, 0, def.Id, Zone.Hand);
            TestHelpers.TapAllLands(eng, 0);
            TestHelpers.Cast(eng, 0, hid, of);
            TestHelpers.ResolveAll(eng);
            if (!eng.Log.Skip(log).OfType<SpellResolvedEvent>().Any(e => e.Outcome == SpellOutcome.AbilityEffects)) throw new Exception("the list spell did not resolve through the runner");
        }
        Validate(eng);
        return "smoke scenario completed; state valid";
    }

    // --- expect evaluation (semantic assertions on top of the smoke scenario) ---

    private static GameState StateAt(GameEngine eng, int seq)
        => GameEngine.RebuildFromLog(eng.Log.TakeWhile(e => e.Seq <= seq).ToList());

    private static int DrawsIn(GameEngine eng, int fromSeq, int toSeq, int player)
        => eng.Log.OfType<CardDrawnEvent>().Count(d => d.Seq > fromSeq && d.Seq <= toSeq && d.PlayerIndex == player);

    private static int LifeDeltaIn(GameEngine eng, int fromSeq, int toSeq, int player)
        => StateAt(eng, toSeq).Players[player].Life - StateAt(eng, fromSeq).Players[player].Life;

    private static bool ZoneDeathIn(GameEngine eng, int fromSeq, int toSeq)
        => eng.Log.OfType<ObjectMovedZoneEvent>().Any(m => m.Seq > fromSeq && m.Seq <= toSeq
            && m.FromZone == Zone.Battlefield && m.NewObject.Zone == Zone.Graveyard);

    private static Dictionary<string, JsonElement> ExpectMap(string? expectRaw)
    {
        var map = new Dictionary<string, JsonElement>();
        if (expectRaw == null) return map;
        using var doc = JsonDocument.Parse(expectRaw);
        foreach (var p in doc.RootElement.EnumerateObject())
            map[p.Name] = p.Value.Clone();
        foreach (var k in map.Keys)
            if (k != "draws" && k != "lifeGained" && k != "lifeLost" && k != "targetDestroyed" && k != "triggerPlaced")
                throw new Exception($"unknown expect key '{k}' (known: draws, lifeGained, lifeLost, targetDestroyed, triggerPlaced)");
        return map;
    }

    private static string ExpectSuffix(Dictionary<string, JsonElement> map, List<string> checked_)
        => map.Count == 0 ? "" : "; expect ok (" + string.Join(", ", checked_) + ")";

    private static string EvaluateSpellExpect(GameEngine eng, CardDefinition def, string? expectRaw)
    {
        var map = ExpectMap(expectRaw);
        if (map.Count == 0) return "";
        var cast = eng.Log.OfType<SpellCastEvent>().FirstOrDefault(e => e.DefinitionId == def.Id);
        if (cast == null) throw new Exception("expect: no cast of " + def.Id + " in the log");
        var resolve = eng.Log.OfType<SpellResolvedEvent>().FirstOrDefault(e => e.StackId == cast.StackId && e.Seq > cast.Seq);
        if (resolve == null) throw new Exception("expect: no resolution of " + def.Id + " in the log");
        var checked_ = new List<string>();
        if (map.TryGetValue("draws", out var draws))
        {
            int want = draws.GetInt32(), got = DrawsIn(eng, cast.Seq, resolve.Seq, 0);
            if (got != want) throw new Exception($"expect mismatch: draws {got} != {want}");
            checked_.Add($"draws={got}");
        }
        if (map.TryGetValue("lifeGained", out var life))
        {
            int want = life.GetInt32(), got = LifeDeltaIn(eng, cast.Seq, resolve.Seq, 0);
            if (got != want) throw new Exception($"expect mismatch: lifeGained {got} != {want}");
            checked_.Add($"lifeGained={got}");
        }
        if (map.TryGetValue("lifeLost", out var lost))
        {
            // Opponents of the caster (player 1 in 2-player smoke games).
            int want = lost.GetInt32(), got = Math.Max(0, -LifeDeltaIn(eng, cast.Seq, resolve.Seq, 1));
            if (got != want) throw new Exception($"expect mismatch: lifeLost {got} != {want}");
            checked_.Add($"lifeLost={got}");
        }
        if (map.TryGetValue("targetDestroyed", out var td))
        {
            bool want = td.ValueKind == JsonValueKind.True, got = ZoneDeathIn(eng, cast.Seq, resolve.Seq);
            if (got != want) throw new Exception($"expect mismatch: targetDestroyed {got} != {want}");
            checked_.Add($"targetDestroyed={got.ToString().ToLower()}");
        }
        if (map.TryGetValue("triggerPlaced", out var tp))
        {
            bool want = tp.ValueKind == JsonValueKind.True;
            bool got = eng.Log.OfType<TriggerPlacedEvent>()
                .Any(e => e.DefinitionId == def.Id && e.Seq > cast.Seq && e.Seq <= resolve.Seq);
            if (got != want) throw new Exception($"expect mismatch: triggerPlaced {got} != {want}");
            checked_.Add($"triggerPlaced={got.ToString().ToLower()}");
        }
        return ExpectSuffix(map, checked_);
    }

    private static string EvaluateTriggerExpect(GameEngine eng, CardDefinition def, string? expectRaw)
    {
        var map = ExpectMap(expectRaw);
        if (map.Count == 0) return "";
        var placed = eng.Log.OfType<TriggerPlacedEvent>().Where(e => e.DefinitionId == def.Id).ToList();
        var checked_ = new List<string>();
        if (map.TryGetValue("triggerPlaced", out var tp))
        {
            bool want = tp.ValueKind == JsonValueKind.True, got = placed.Count > 0;
            if (got != want) throw new Exception($"expect mismatch: triggerPlaced {got} != {want}");
            checked_.Add($"triggerPlaced={got.ToString().ToLower()}");
        }
        if (map.TryGetValue("draws", out var draws) || map.TryGetValue("lifeGained", out var life) || map.TryGetValue("lifeLost", out var lost))
        {
            int totalDraws = 0, totalLife = 0, totalLost = 0;
            foreach (var p in placed)
            {
                var resolve = eng.Log.OfType<SpellResolvedEvent>()
                    .FirstOrDefault(e => e.StackId == p.StackId && e.Seq > p.Seq);
                if (resolve == null) throw new Exception($"expect: trigger placement #{p.StackId} never resolved");
                totalDraws += DrawsIn(eng, p.Seq, resolve.Seq, p.Controller);
                totalLife += LifeDeltaIn(eng, p.Seq, resolve.Seq, p.Controller);
                totalLost += Math.Max(0, -LifeDeltaIn(eng, p.Seq, resolve.Seq, 1 - p.Controller));
            }
            if (map.TryGetValue("draws", out var d2))
            {
                int want = d2.GetInt32();
                if (totalDraws != want) throw new Exception($"expect mismatch: draws {totalDraws} != {want}");
                checked_.Add($"draws={totalDraws}");
            }
            if (map.TryGetValue("lifeGained", out var l2))
            {
                int want = l2.GetInt32();
                if (totalLife != want) throw new Exception($"expect mismatch: lifeGained {totalLife} != {want}");
                checked_.Add($"lifeGained={totalLife}");
            }
            if (map.TryGetValue("lifeLost", out var l3))
            {
                int want = l3.GetInt32();
                if (totalLost != want) throw new Exception($"expect mismatch: lifeLost {totalLost} != {want}");
                checked_.Add($"lifeLost={totalLost}");
            }
        }
        if (map.TryGetValue("targetDestroyed", out _))
            throw new Exception("expect 'targetDestroyed' applies to spells only");
        return ExpectSuffix(map, checked_);
    }
}

/// <summary>0.3.31 (ruling 767b7d2, compiler finding 2: Force of Savagery, an 8/0): the permanent entered the battlefield and a
/// state-based action put it into the graveyard before the stage could probe it (704.5f, toughness 0). That is the card working, so
/// the smoke stage ends with a pass that says so; the replay is checked first.</summary>
internal sealed class EnteredThenLeft : Exception
{
    private EnteredThenLeft(string m) : base(m) { }
    internal static void ThrowIf(GameEngine eng, string defId, int mark)
    {
        var moves = eng.Log.Skip(mark).OfType<ObjectMovedZoneEvent>().ToList();
        var entered = moves.FirstOrDefault(m => m.NewObject.Zone == Zone.Battlefield && m.NewObject.DefinitionId == defId);
        if (entered == null) return;
        var left = moves.FirstOrDefault(m => m.OldObjectId == entered.NewObject.Id && m.Seq > entered.Seq && m.Reason.StartsWith("704.", StringComparison.Ordinal));
        if (left == null) return;
        if (!GameSerialization.StatesEqual(eng.State, GameEngine.RebuildFromLog(eng.Log.ToList()))) throw new Exception("replay-from-log must equal live state");
        throw new EnteredThenLeft($"smoke scenario completed; state valid; {defId} entered, then left by a state-based action ({left.Reason})");
    }
}
