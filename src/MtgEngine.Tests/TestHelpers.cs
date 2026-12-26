using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
// Shared helpers: load cards, build engines, drive decisions deterministically.
using System.IO;

namespace MtgEngine.Tests;

public static class TestHelpers
{
    private static CardDatabase? _cards;

    /// <summary>D0 (ruling 19f32e5): the published `check-card` reads no file but its argument (I1 for the distributed
    /// checker), so it takes the stage cards from the embedded copy of `src/cards.json` (pinned equal by
    /// DTests.Test_D0_EmbeddedCardsEqualCardsJson). Set by Program for check-card.</summary>
    internal static bool EmbeddedOnly { get; set; }

    public static CardDatabase Cards()
    {
        if (_cards != null) return _cards;
        if (EmbeddedOnly) { _cards = CardDatabase.FromJson(EmbeddedCards.Json); return _cards; }
        string[] candidates =
        {
            "cards.json",
            "../cards.json",
            "../../cards.json",
            "../../../cards.json",
            "src/cards.json",
            "../src/cards.json",
            "MtgEngine.Tests/cards.json",
            "/src/cards.json",
        };
        // Also try relative to AppContext base dir.
        var extras = new List<string>();
        string baseDir = AppContext.BaseDirectory;
        for (int i = 0; i < 6; i++)
        {
            extras.Add(Path.Combine(baseDir, "cards.json"));
            extras.Add(Path.Combine(baseDir, "..", "cards.json"));
            baseDir = Path.Combine(baseDir, "..");
        }
        foreach (var c in candidates.Concat(extras))
        {
            try { if (File.Exists(c)) { _cards = CardDatabase.FromJson(File.ReadAllText(c)); return _cards; } }
            catch { }
        }
        // Last resort: walk up from CWD looking for src/cards.json or cards.json.
        string dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 8 && dir != null; i++)
        {
            foreach (var name in new[] { "cards.json", Path.Combine("src", "cards.json") })
            {
                string p = Path.Combine(dir, name);
                if (File.Exists(p)) { _cards = CardDatabase.FromJson(File.ReadAllText(p)); return _cards; }
            }
            dir = Path.GetDirectoryName(dir)!;
        }
        // Embedded fallback (browser WASM has no workspace FS): always available.
        _cards = CardDatabase.FromJson(EmbeddedCards.Json);
        return _cards;
    }

    public static List<string> Deck(params (string id, int n)[] parts)
    {
        var d = new List<string>();
        foreach (var (id, n) in parts) for (int i = 0; i < n; i++) d.Add(id);
        return d;
    }

    /// <summary>Standard 40-card test deck: lands + bears + spells (deterministic).</summary>
    public static List<string> StandardDeck(string landId = "forest")
        => Deck((landId, 24), ("grizzly", 4), ("divination", 4), ("murder", 4), ("cancel", 4));

    public static List<string> LandHeavyDeck(string landId, int lands, string filler, int fillN)
        => Deck((landId, lands), (filler, fillN));

    public static GameEngine NewGame(List<List<string>> decks, ulong seed = 1, CardDatabase? db = null)
        => GameEngine.NewGame(new NewGameOptions
        {
            PlayerCount = decks.Count,
            Decklists = decks,
            Seed = seed,
            Cards = db ?? Cards(),
        });

    public static GameEngine New2P(ulong seed = 1, string land = "forest")
        => NewGame(new List<List<string>> { StandardDeck(land), StandardDeck(land) }, seed);

    // --- decision drivers ---

    public static void KeepAllMulligans(GameEngine eng)
    {
        int guard = 0;
        while (eng.Pending is MulliganRequest mr && guard++ < 20)
        {
            var r = eng.SubmitDecision(new MulliganResponse(mr.RequestId, mr.PlayerIndex, true));
            if (!r.Ok) throw new Exception("KeepAll failed: " + r.Rejection?.Reason);
        }
        guard = 0;
        while (eng.Pending is BottomCardsRequest br && guard++ < 20)
        {
            var bottom = br.HandCardIds.Take(br.CountToBottom).ToImmutableArray();
            var r = eng.SubmitDecision(new BottomCardsResponse(br.RequestId, br.PlayerIndex, bottom));
            if (!r.Ok) throw new Exception("Bottom failed: " + r.Rejection?.Reason);
        }
    }

    /// <summary>Pass priority for the pending player. Handles trigger-order + discard automatically.</summary>
    public static void Pass(GameEngine eng)
    {
        AutoHandleNonPriority(eng);
        if (eng.Pending is not PriorityActionRequest pr)
            throw new Exception($"Expected priority request, got {eng.Pending?.GetType().Name ?? "null"}.");
        var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
        if (!r.Ok) throw new Exception("Pass failed: " + r.Rejection?.Reason);
    }

    /// <summary>When false, AutoHandleNonPriority leaves ReplacementOrderRequest
    /// pending so a test can answer with a custom order (default true: answer
    /// with the proposed order, reproducing pre-616.1 behavior).</summary>
    public static bool AutoAnswerReplacementOrder = true;
    /// <summary>0.3.38 (D71): answer EntryChoiceRequests (reveal / copy / choose as it enters) automatically.</summary>
    internal static bool AutoAnswerEntryChoice = true;
    internal static string? EntryWant;
    internal static string EntryPick(EntryChoiceRequest ecr, Random? rng)
    {
        if (EntryWant is { } want && ecr.Options.Contains(want)) return want; // batch 7b: a test names the type to choose
        if (rng == null) return ecr.Options.Length > 0 ? ecr.Options[0] : "none";
        int n = ecr.Options.Length + (ecr.AllowNone ? 1 : 0);
        int i = rng.Next(n);
        return i < ecr.Options.Length ? ecr.Options[i] : "none";
    }

    /// <summary>When false, AutoHandleNonPriority leaves ChooseCopyTargetsRequest
    /// pending so a test can answer explicitly (default true: keep the copied
    /// spell's targets when legal, else the first legal options).</summary>
    public static bool AutoAnswerChooseCopyTargets = true;
    /// <summary>0.3.38 (§7.2, K3): answer a triggered ability's target question (603.3d, several legal targets): an opponent
    /// player when one is offered, else the first option. Off by default (tests answer it); check-card turns it on.</summary>
    internal static bool AutoAnswerTriggerTargets;
    /// <summary>I: answer SearchLibrary/ArrangeLibraryTop/AssignFoundCards deterministically (SearchBot, rng null).</summary>
    public static bool AutoAnswerSearch = true;
    /// <summary>0.3.29: the answer AutoHandleNonPriority gives an OptionalEffectRequest ("you may"); null leaves it pending.</summary>
    public static bool? AutoOptionalUse = true;
    /// <summary>0.3.50: AutoHandleNonPriority answers a ScryRequest (every card stays on top) unless a test turns this off.</summary>
    public static bool AutoScry = true;
    /// <summary>0.3.42 (609.7a): answer a ChooseSourceRequest with the first source listed; false leaves it pending.</summary>
    public static bool AutoAnswerChooseSource = true;
    /// <summary>0.3.42 (D77): answer an AttackCostRequest with its suggested sources; false leaves it pending.</summary>
    public static bool AutoAnswerAttackCost = true;
    public static bool AutoAnswerManaMix = true;
    /// <summary>D103: tests that answer "you may pay {X}" themselves turn this off.</summary>
    public static bool AutoAnswerPayX = true;
    /// <summary>0.3.42: the order AutoHandleNonPriority gives a ReplacementOrderRequest (null = the proposed order).</summary>
    public static Func<ReplacementOrderRequest, ImmutableArray<int>>? ReplacementOrderPicker;
    /// <summary>0.3.30: answers to "you may" questions, in order (then <see cref="AutoOptionalUse"/>): a chain that asks twice.</summary>
    public static System.Collections.Generic.Queue<bool>? AutoOptionalScript = null;

    /// <summary>Auto-answer trigger-order (keep APNAP order), replacement-order
    /// (keep proposed timestamp-then-id order = pre-616.1 behavior), and discard (first N) until priority/mulligan/gameover.</summary>
    public static void AutoHandleNonPriority(GameEngine eng, Random? rng = null)
    {
        int guard = 0;
        while (guard++ < 50)
        {
            if (AutoAnswerTriggerTargets && eng.Pending is AbilityTargetsRequest { TriggerId: not null } atq && atq.Options.Length > 0)
            {
                var pick = atq.Options.FirstOrDefault(o => o.Type == TargetType.Player && o.Id != atq.PlayerIndex) ?? atq.Options[0];
                var rt = eng.SubmitDecision(new AbilityTargetsResponse(atq.RequestId, atq.PlayerIndex, ImmutableArray.Create(new Target(pick.Type, pick.Id))));
                if (!rt.Ok) throw new Exception("trigger target answer rejected: " + rt.Rejection?.Reason);
                continue;
            }
            if (AutoAnswerManaMix && eng.Pending is ChooseManaMixRequest mxq) // D102: any answer that adds up
            {
                if (eng.SubmitDecision(ManaMixTests.AnyMix(mxq, rng ?? new Random(1))) is { Ok: false } mr) throw new Exception("mana mix failed: " + mr.Rejection?.Reason);
                continue;
            }
            if (AutoAnswerPayX && eng.Pending is ChooseXRequest { SourceStackId: not null } pxq) // D103: "you may pay {X}" as an ability resolves: 2, or the most that can be paid
            {
                if (eng.SubmitDecision(rng != null ? XCostTests.AnyX(pxq, rng) : new ChooseXResponse(pxq.RequestId, pxq.PlayerIndex, Math.Min(2, pxq.Most))) is { Ok: false } xr) throw new Exception("pay X failed: " + xr.Rejection?.Reason);
                continue;
            }
            if (eng.Pending is TriggerOrderRequest tor)
            {
                ImmutableArray<int> order = tor.TriggerIds;
                if (rng != null) order = order.OrderBy(_ => rng.Next()).ToImmutableArray();
                var r = eng.SubmitDecision(new TriggerOrderResponse(tor.RequestId, tor.PlayerIndex, order));
                if (!r.Ok) throw new Exception("TriggerOrder failed: " + r.Rejection?.Reason);
                continue;
            }
            if (AutoAnswerReplacementOrder && eng.Pending is ReplacementOrderRequest ror)
            {
                // Default = proposed order (today's deterministic application order); a test may supply its own (0.3.42).
                ImmutableArray<int> order = ReplacementOrderPicker?.Invoke(ror) ?? ror.CandidateReplacementIds;
                if (rng != null) order = order.OrderBy(_ => rng.Next()).ToImmutableArray();
                var r = eng.SubmitDecision(new ReplacementOrderResponse(ror.RequestId, ror.PlayerIndex, order));
                if (!r.Ok) throw new Exception("ReplacementOrder failed: " + r.Rejection?.Reason);
                continue;
            }
            if (AutoAnswerEntryChoice && eng.Pending is EntryChoiceRequest ecr)
            {
                // 0.3.38 (D71): default = the first option (reveal the first matching card, copy the first permanent, choose the
                // first type/colour); seeded: any option, or none where the choice is optional.
                string pick = EntryPick(ecr, rng);
                var r = eng.SubmitDecision(new EntryChoiceResponse(ecr.RequestId, ecr.PlayerIndex, pick));
                if (!r.Ok) throw new Exception("EntryChoice failed: " + r.Rejection?.Reason);
                continue;
            }
            if (AutoAnswerAttackCost && eng.Pending is AttackCostRequest acq) // 0.3.42 (D77): the suggested sources, default halves
            {
                var r = eng.SubmitDecision(AttackCostBot.Respond(acq, null));
                if (!r.Ok) throw new Exception("AttackCost failed: " + r.Rejection?.Reason);
                continue;
            }
            if (AutoAnswerChooseSource && eng.Pending is ChooseSourceRequest csq && !csq.Options.IsEmpty)
            {
                var pickSrc = rng != null ? csq.Options[rng.Next(csq.Options.Length)] : csq.Options[0];
                var r = eng.SubmitDecision(new ChooseSourceResponse(csq.RequestId, csq.PlayerIndex, pickSrc));
                if (!r.Ok) throw new Exception("ChooseSource failed: " + r.Rejection?.Reason);
                continue;
            }
            if (AutoAnswerSearch && SearchBot.Respond(eng.Pending, null) is DecisionResponse sresp) // I: deterministic search answers
            {
                var r = eng.SubmitDecision(sresp);
                if (!r.Ok) throw new Exception("search auto-answer failed: " + r.Rejection?.Reason);
                continue;
            }
            if (AutoAnswerChooseCopyTargets && eng.Pending is ChooseCopyTargetsRequest ccr)
            {
                // Default = the copied spell's current targets when still legal
                // for the copied def, else the first N legal options.
                var cdef = eng.Cards.Get(ccr.CopiedDefinitionId);
                var cur = eng.State.Stack.FirstOrDefault(s => s.StackId == ccr.SourceStackId);
                ImmutableArray<Target> tgts;
                if (ccr.Current != null) tgts = rng != null ? LeaveTests.CopyPicks(eng, ccr, rng) : ImmutableArray<Target>.Empty; // 115.7d: empty keeps them
                else if (cur != null && cur.Targets.Length == cdef.TargetsRequired
                    && cur.Targets.All(t => ccr.Options.Any(o => o.Type == t.Type && o.Id == t.Id)))
                    tgts = cur.Targets;
                else
                {
                    var order = rng != null ? ccr.Options.OrderBy(_ => rng.Next()).ToImmutableArray() : ccr.Options;
                    tgts = order.Take(cdef.TargetsRequired).Select(o => new Target(o.Type, o.Id)).ToImmutableArray();
                }
                var r = eng.SubmitDecision(new ChooseCopyTargetsResponse(ccr.RequestId, ccr.PlayerIndex, tgts));
                if (!r.Ok) throw new Exception("ChooseCopyTargets failed: " + r.Rejection?.Reason);
                continue;
            }
            // E8b (608.2g): a payment during resolution: the suggested sources, the first way to pay
            if (eng.Pending is ManaSourcesRequest { SourceStackId: not null } or AbilityManaPaymentRequest { SourceStackId: not null })
            {
                var r = eng.SubmitDecision(eng.Pending is ManaSourcesRequest ms ? ManaSourcesBot.Respond(ms, null)
                    : new AbilityManaPaymentResponse(eng.Pending.RequestId, eng.Pending.PlayerIndex, 0));
                if (!r.Ok) throw new Exception("payment failed: " + r.Rejection?.Reason);
                continue;
            }
            if ((AutoOptionalUse is bool || AutoOptionalScript is { Count: > 0 }) && eng.Pending is OptionalEffectRequest oer) // 0.3.29
            {
                bool use = AutoOptionalScript is { Count: > 0 } script ? script.Dequeue() : AutoOptionalUse!.Value; // 0.3.30
                var r = eng.SubmitDecision(new OptionalEffectResponse(oer.RequestId, oer.PlayerIndex, use));
                if (!r.Ok) throw new Exception("OptionalEffect failed: " + r.Rejection?.Reason);
                continue;
            }
            if (eng.Pending is DiscardRequest dr)
            {
                var disc = dr.HandCardIds.Take(dr.CountToDiscard).ToImmutableArray();
                var r = eng.SubmitDecision(new DiscardResponse(dr.RequestId, dr.PlayerIndex, disc));
                if (!r.Ok) throw new Exception("Discard failed: " + r.Rejection?.Reason);
                continue;
            }
            if (eng.Pending is FreeCastRequest fcr) // D100: nothing is cast
            {
                var r = eng.SubmitDecision(new FreeCastResponse(fcr.RequestId, fcr.PlayerIndex, null));
                if (!r.Ok) throw new Exception("free cast declined failed: " + r.Rejection?.Reason);
                continue;
            }
            if (AutoScry && eng.Pending is ScryRequest scq) // 0.3.50: every card stays on top in its order
            {
                var r = eng.SubmitDecision(new ScryResponse(scq.RequestId, scq.PlayerIndex, scq.Cards, ImmutableArray<int>.Empty));
                if (!r.Ok) throw new Exception("Scry failed: " + r.Rejection?.Reason);
                continue;
            }
            if (eng.Pending is ProliferateRequest plr) // E9b: everything listed
            {
                var pr1 = eng.SubmitDecision(new ProliferateResponse(plr.RequestId, plr.PlayerIndex, plr.Permanents, plr.Players));
                if (!pr1.Ok) throw new Exception("Proliferate failed: " + pr1.Rejection?.Reason);
                continue;
            }
            if (eng.Pending is LibraryLookRequest llr) // E8b: the first card that may be taken
            {
                var lr = eng.SubmitDecision(new LibraryLookResponse(llr.RequestId, llr.PlayerIndex, llr.Eligible.Take(1).ToImmutableArray(), ImmutableArray<int>.Empty));
                if (!lr.Ok) throw new Exception("LibraryLook failed: " + lr.Rejection?.Reason);
                continue;
            }
            if (eng.Pending is ChooseWordRequest cwr) // E8b: the first word
            {
                var wr = eng.SubmitDecision(new ChooseWordResponse(cwr.RequestId, cwr.PlayerIndex, cwr.Options[0]));
                if (!wr.Ok) throw new Exception("ChooseWord failed: " + wr.Rejection?.Reason);
                continue;
            }
            if (eng.Pending is ChooseObjectsRequest cor) // 0.3.48: the first Count options
            {
                var r = eng.SubmitDecision(new ChooseObjectsResponse(cor.RequestId, cor.PlayerIndex, cor.Options.Take(cor.Count).ToImmutableArray()));
                if (!r.Ok) throw new Exception("ChooseObjects failed: " + r.Rejection?.Reason);
                continue;
            }
            return;
        }
        throw new Exception("AutoHandleNonPriority guard tripped.");
    }

    /// <summary>Auto-answer combat declarations with empty blocks (keeps old pass-through tests moving).</summary>
    public static void AutoHandleCombat(GameEngine eng, Random? rng = null)
    {
        int guard = 0;
        while (guard++ < 20)
        {
            switch (eng.Pending)
            {
                case DeclareAttackersRequest dar:
                    {
                        var r = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, dar.PlayerIndex, dar.Suggested ?? ImmutableArray<AttackAssignment>.Empty));
                        if (!r.Ok) throw new Exception("AutoDeclareAttackers failed: " + r.Rejection?.Reason);
                        continue;
                    }
                case DeclareBlockersRequest dbr:
                    {
                        var r = eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex, dbr.Suggested ?? ImmutableArray<BlockAssignment>.Empty));
                        if (!r.Ok) throw new Exception("AutoDeclareBlockers failed: " + r.Rejection?.Reason);
                        continue;
                    }
                case OrderBlockersRequest obr:
                    {
                        var r = eng.SubmitDecision(new OrderBlockersResponse(obr.RequestId, obr.PlayerIndex, obr.BlockerIds));
                        if (!r.Ok) throw new Exception("AutoOrderBlockers failed: " + r.Rejection?.Reason);
                        continue;
                    }
                default: return;
            }
        }
        throw new Exception("AutoHandleCombat guard tripped.");
    }

    public static void PassUntil(GameEngine eng, Func<GameEngine, bool> done, int maxPasses = 500)
    {
        int n = 0;
        while (!done(eng))
        {
            if (n++ > maxPasses) throw new Exception("PassUntil: too many passes (possible infinite loop).");
            if (eng.State.IsGameOver) return;
            AutoHandleNonPriority(eng);
            AutoHandleCombat(eng);
            if (eng.Pending is PriorityActionRequest pr)
            {
                var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                if (!r.Ok) throw new Exception("PassUntil pass failed: " + r.Rejection?.Reason);
            }
            else if (eng.Pending is null) return;
            else throw new Exception($"PassUntil stuck on {eng.Pending.GetType().Name}.");
        }
    }

    public static void GoToMain1(GameEngine eng)
    {
        PassUntil(eng, e => e.State.Status == GameStatus.InProgress && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest);
    }

    public static void GoToStep(GameEngine eng, TurnStep step, int? turn = null)
    {
        PassUntil(eng, e => e.State.Step == step && (turn == null || e.State.TurnNumber == turn) && e.Pending is PriorityActionRequest);
    }

    public static int HandCardOf(GameEngine eng, int player, string defId)
    {
        foreach (var hid in eng.State.Players[player].Hand)
        {
            var o = eng.State.Objects[hid];
            if (o.DefinitionId.Equals(defId, StringComparison.OrdinalIgnoreCase)) return hid;
        }
        return -1;
    }

    public static void PutInHand(GameEngine eng, int player, string defId)
    {
        // Test-only helper: not used (hands are driven by draws). Kept for API symmetry.
        throw new NotSupportedException("PutInHand not supported; design decks deterministically instead.");
    }

    /// <summary>Play a land from hand (must be pending priority for player).</summary>
    public static void PlayLand(GameEngine eng, int player, int handCardId)
    {
        AutoHandleNonPriority(eng);
        if (eng.Pending is not PriorityActionRequest pr || pr.PlayerIndex != player)
            throw new Exception($"PlayLand: expected priority for {player}, got {eng.Pending?.GetType().Name}.");
        var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, player, PriorityActionType.PlayLand, handCardId));
        if (!r.Ok) throw new Exception("PlayLand failed: " + r.Rejection?.Reason);
    }

    /// <summary>Activate a mana ability (tap land).</summary>
    public static void TapForMana(GameEngine eng, int player, int battlefieldId)
    {
        AutoHandleNonPriority(eng);
        if (eng.Pending is not PriorityActionRequest pr || pr.PlayerIndex != player)
            throw new Exception($"TapForMana: expected priority for {player}.");
        var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, player, PriorityActionType.ActivateManaAbility, battlefieldId));
        if (!r.Ok) throw new Exception("TapForMana failed: " + r.Rejection?.Reason);
    }

    public static void TapAllLands(GameEngine eng, int player)
    {
        // Tap each untapped mana permanent, passing priority back to `player` between taps.
        int guard = 0;
        while (guard++ < 20)
        {
            AutoHandleNonPriority(eng);
            if (eng.Pending is not PriorityActionRequest pr) return;
            if (pr.PlayerIndex != player)
            {
                // Other player: pass.
                var rp = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                if (!rp.Ok) throw new Exception("TapAll pass failed: " + rp.Rejection?.Reason);
                continue;
            }
            var mana = pr.Available.FirstOrDefault(a => a.Type == PriorityActionType.ActivateManaAbility);
            if (mana == null) return;
            var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, player, PriorityActionType.ActivateManaAbility, mana.CardObjectId, mana.AbilityIndex));
            if (!r.Ok) throw new Exception("TapAll failed: " + r.Rejection?.Reason);
        }
    }

    /// <summary>Cast a spell from hand, auto-picking first legal target + auto-paying generic.</summary>
    public static void Cast(GameEngine eng, int player, int handCardId, int? fixedTarget = null, PriorityActionType action = PriorityActionType.CastSpell)
    {
        AutoHandleNonPriority(eng);
        if (eng.Pending is not PriorityActionRequest pr || pr.PlayerIndex != player)
            throw new Exception($"Cast: expected priority for {player}, got {eng.Pending?.GetType().Name}.");
        var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, player, action, handCardId)); // F: or CastAdventure
        if (!r.Ok) throw new Exception("Cast announce failed: " + r.Rejection?.Reason);
        // Targets?
        AutoHandleNonPriority(eng);
        if (eng.Pending is ChooseXRequest xq) // D96 (107.3a): 2, or the most that can be paid
        {
            var rx = eng.SubmitDecision(new ChooseXResponse(xq.RequestId, player, Math.Min(2, xq.Most)));
            if (!rx.Ok) throw new Exception("Cast X failed: " + rx.Rejection?.Reason);
        }
        if (eng.Pending is TargetSelectionRequest tr)
        {
            ImmutableArray<Target> tgts;
            if (fixedTarget.HasValue)
            {
                var opt = tr.Options.FirstOrDefault(o => o.Id == fixedTarget.Value);
                if (opt == null) throw new Exception($"Cast: fixed target {fixedTarget} not among options [{string.Join(",", tr.Options.Select(o => o.Id))}].");
                tgts = ImmutableArray.Create(new Target(opt.Type, opt.Id));
            }
            else tgts = tr.Options.Take(1).Select(o => new Target(o.Type, o.Id)).ToImmutableArray();
            var rt = eng.SubmitDecision(new TargetSelectionResponse(tr.RequestId, player, tgts));
            if (!rt.Ok) throw new Exception("Cast targets failed: " + rt.Rejection?.Reason);
        }
        AutoHandleNonPriority(eng);
        if (eng.Pending is AbilityCostChoiceRequest { SpellObjectId: not null } sc) // 0.3.48: a spell's discard cost, the first option
        {
            var rc = eng.SubmitDecision(new AbilityCostChoiceResponse(sc.RequestId, player, 0));
            if (!rc.Ok) throw new Exception("Cast cost choice failed: " + rc.Rejection?.Reason);
            AutoHandleNonPriority(eng);
        }
        if (eng.Pending is ManaSourcesRequest { Convoke: not null } cv) // D97: the engine's suggestion (the pool first)
        {
            var rv = eng.SubmitDecision(ManaSourcesBot.Respond(cv, null));
            if (!rv.Ok) throw new Exception("Cast sources failed: " + rv.Rejection?.Reason);
        }
        if (eng.Pending is ManaPaymentRequest mr)
        {
            var rm = eng.SubmitDecision(new ManaPaymentResponse(mr.RequestId, player, null));
            if (!rm.Ok) throw new Exception("Cast mana failed: " + rm.Rejection?.Reason);
        }
    }

    /// <summary>Give player enough tapped mana by tapping all their lands (passes others).</summary>
    public static void EnsureManaAndCast(GameEngine eng, int player, int handCardId, int? fixedTarget = null)
    {
        TapAllLands(eng, player);
        // After tapping, priority may be elsewhere; pass others until back to player.
        int guard = 0;
        while (guard++ < 30)
        {
            AutoHandleNonPriority(eng);
            if (eng.Pending is PriorityActionRequest pr && pr.PlayerIndex == player) break;
            if (eng.Pending is PriorityActionRequest pr2)
            {
                var r = eng.SubmitDecision(new PriorityActionResponse(pr2.RequestId, pr2.PlayerIndex, PriorityActionType.Pass));
                if (!r.Ok) throw new Exception("EnsureMana pass failed: " + r.Rejection?.Reason);
            }
            else break;
        }
        Cast(eng, player, handCardId, fixedTarget);
    }

    /// <summary>Resolve the stack fully (all players pass until empty), handling triggers/discards.</summary>
    /// Ruling a079afb finding 2: it settles. When the last resolution queues two or more triggers for one player, the stack is
    /// empty while a TriggerOrderRequest is pending; the loop keeps going until both the stack and the trigger queue are empty.
    public static void ResolveAll(GameEngine eng, int maxSteps = 500)
    {
        int n = 0;
        while ((!eng.State.Stack.IsEmpty || !eng.State.QueuedTriggers.IsEmpty) && n++ < maxSteps)
        {
            if (eng.State.IsGameOver) return;
            AutoHandleNonPriority(eng);
            if (eng.State.Stack.IsEmpty && eng.State.QueuedTriggers.IsEmpty) break;
            if (eng.State.Stack.IsEmpty && eng.Pending is PriorityActionRequest)
                throw new Exception($"ResolveAll: {eng.State.QueuedTriggers.Length} trigger(s) queued with an empty stack and priority pending");
            if (eng.Pending is PriorityActionRequest pr)
            {
                var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                if (!r.Ok) throw new Exception("ResolveAll pass failed: " + r.Rejection?.Reason);
            }
            else if (eng.Pending is null) return;
            else throw new Exception($"ResolveAll stuck on {eng.Pending.GetType().Name}");
        }
        if (!eng.State.Stack.IsEmpty || (!eng.State.IsGameOver && !eng.State.QueuedTriggers.IsEmpty))
            throw new Exception("ResolveAll: stack or trigger queue not empty after max steps.");
    }

    /// <summary>Cast a creature from hand and resolve it; returns its battlefield id.
    /// Always advances to the player's NEXT main phase first, so mana is untapped.</summary>
    public static int SetupCreature(GameEngine eng, int player, string defId)
    {
        int t0 = eng.State.TurnNumber;
        PassUntil(eng, e => e.State.TurnNumber > t0 && e.State.Step == TurnStep.Main1
            && e.State.ActivePlayer == player && e.Pending is PriorityActionRequest);
        GoToMainFor(eng, player);
        DrawUntilHas(eng, player, defId, 1);
        GoToMainFor(eng, player);
        var before = new HashSet<int>(eng.State.Battlefield);
        int c = HandCardOf(eng, player, defId);
        if (c < 0) throw new Exception($"SetupCreature: {player} never drew {defId}.");
        PlayLandThenTapAll(eng, player);
        Cast(eng, player, c);
        ResolveAll(eng);
        foreach (var id in eng.State.Battlefield)
            if (!before.Contains(id) && eng.State.Objects[id].DefinitionId == defId && eng.State.Objects[id].ControllerIndex == player) return id;
        throw new Exception($"SetupCreature: {defId} did not enter.");
    }

    /// <summary>Pass (handling triggers/discards, auto-skipping other combats) until
    /// DeclareAttackersRequest for <paramref name="attacker"/> is pending. Returns it.</summary>
    public static DeclareAttackersRequest PassToDeclare(GameEngine eng, int attacker, int maxPasses = 1200)
    {
        int n = 0;
        while (n++ < maxPasses)
        {
            if (eng.State.IsGameOver) throw new Exception("PassToDeclare: game over before declarations.");
            AutoHandleNonPriority(eng);
            var p = eng.Pending;
            if (p is DeclareAttackersRequest dar)
            {
                if (dar.PlayerIndex == attacker) return dar;
                var r0 = eng.SubmitDecision(new DeclareAttackersResponse(dar.RequestId, dar.PlayerIndex, ImmutableArray<AttackAssignment>.Empty));
                if (!r0.Ok) throw new Exception("PassToDeclare auto-attack failed: " + r0.Rejection?.Reason);
                continue;
            }
            if (p is DeclareBlockersRequest dbr)
            {
                var r0 = eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex, dbr.Suggested ?? ImmutableArray<BlockAssignment>.Empty));
                if (!r0.Ok) throw new Exception("PassToDeclare auto-block failed: " + r0.Rejection?.Reason);
                continue;
            }
            if (p is OrderBlockersRequest obr)
            {
                var r0 = eng.SubmitDecision(new OrderBlockersResponse(obr.RequestId, obr.PlayerIndex, obr.BlockerIds));
                if (!r0.Ok) throw new Exception("PassToDeclare auto-order failed: " + r0.Rejection?.Reason);
                continue;
            }
            if (p is PriorityActionRequest pr)
            {
                var r0 = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                if (!r0.Ok) throw new Exception("PassToDeclare pass failed: " + r0.Rejection?.Reason);
                continue;
            }
            if (p == null) throw new Exception("PassToDeclare: no pending (game idle).");
            throw new Exception($"PassToDeclare stuck on {p.GetType().Name}.");
        }
        throw new Exception("PassToDeclare: too many passes.");
    }

    /// <summary>After attackers are declared, drive the rest of combat: blockers via
    /// <paramref name="pickBlockers"/> (empty by default), orders identity, priority passes.
    /// Stops at Main2/End/Cleanup priority, turn change, or game over.</summary>
    public static void FinishCombat(GameEngine eng, Func<DeclareBlockersRequest, ImmutableArray<BlockAssignment>>? pickBlockers = null, int maxPasses = 1200)
    {
        int turn = eng.State.TurnNumber;
        int n = 0;
        while (n++ < maxPasses)
        {
            if (eng.State.IsGameOver) return;
            AutoHandleNonPriority(eng);
            var p = eng.Pending;
            if (p == null) return;
            if (p is DeclareBlockersRequest dbr)
            {
                var a = pickBlockers != null ? pickBlockers(dbr) : dbr.Suggested ?? ImmutableArray<BlockAssignment>.Empty; // 0.3.42: obeys 509.1c
                var r = eng.SubmitDecision(new DeclareBlockersResponse(dbr.RequestId, dbr.PlayerIndex, a));
                if (!r.Ok) throw new Exception("FinishCombat block failed: " + r.Rejection?.Reason);
                continue;
            }
            if (p is OrderBlockersRequest obr)
            {
                var r = eng.SubmitDecision(new OrderBlockersResponse(obr.RequestId, obr.PlayerIndex, obr.BlockerIds));
                if (!r.Ok) throw new Exception("FinishCombat order failed: " + r.Rejection?.Reason);
                continue;
            }
            if (p is DeclareAttackersRequest) return; // next combat; done with this one
            if (p is PriorityActionRequest pr)
            {
                if (eng.State.TurnNumber != turn) return;
                if (eng.State.Step == TurnStep.Main2 || eng.State.Step == TurnStep.End || eng.State.Step == TurnStep.Cleanup) return;
                var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                if (!r.Ok) throw new Exception("FinishCombat pass failed: " + r.Rejection?.Reason);
                continue;
            }
            throw new Exception($"FinishCombat stuck on {p.GetType().Name} step {eng.State.Step}.");
        }
        throw new Exception("FinishCombat: too many passes.");
    }

    /// <summary>Pass to the attacker's next Main1 (a full round; combats auto-skipped),
    /// then to their DeclareAttackers step. Creatures cast earlier are no longer sick.</summary>
    public static DeclareAttackersRequest SetupAttack(GameEngine eng, int attacker)
    {
        int t = eng.State.TurnNumber;
        PassUntil(eng, e => e.State.TurnNumber >= t + 2 && e.State.Step == TurnStep.Main1 && e.Pending is PriorityActionRequest);
        return PassToDeclare(eng, attacker);
    }

    /// <summary>Go to a main phase where <paramref name="player"/> is active and holds priority.</summary>
    public static void GoToMainFor(GameEngine eng, int player, int minTurn = 1, int maxPasses = 800)
    {
        PassUntil(eng, e => e.State.Status == GameStatus.InProgress
            && e.State.Step == TurnStep.Main1
            && e.State.ActivePlayer == player
            && e.Pending is PriorityActionRequest pr && pr.PlayerIndex == player, maxPasses);
        // Also accept Main2 as fallback if Main1 missed? Keep Main1 only for determinism.
        if (!(eng.Pending is PriorityActionRequest p2 && p2.PlayerIndex == player && eng.State.Step == TurnStep.Main1 && eng.State.ActivePlayer == player))
            throw new Exception($"GoToMainFor({player}): ended at turn {eng.State.TurnNumber} step {eng.State.Step} pending {eng.Pending?.GetType().Name}");
    }

    /// <summary>Play one land if able (active main, empty stack), then tap all lands. Returns mana total.</summary>
    public static int PlayLandThenTapAll(GameEngine eng, int player)
    {
        AutoHandleNonPriority(eng);
        if (eng.Pending is PriorityActionRequest pr && pr.PlayerIndex == player)
        {
            var land = pr.Available.FirstOrDefault(a => a.Type == PriorityActionType.PlayLand);
            if (land != null)
            {
                var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, player, PriorityActionType.PlayLand, land.CardObjectId));
                if (!r.Ok) throw new Exception("PlayLandThenTapAll play: " + r.Rejection?.Reason);
            }
        }
        TapAllLands(eng, player);
        // Ensure we end with priority for player (pass others).
        int guard = 0;
        while (guard++ < 30)
        {
            AutoHandleNonPriority(eng);
            if (eng.Pending is PriorityActionRequest p && p.PlayerIndex == player) break;
            if (eng.Pending is PriorityActionRequest p2)
            {
                var r = eng.SubmitDecision(new PriorityActionResponse(p2.RequestId, p2.PlayerIndex, PriorityActionType.Pass));
                if (!r.Ok) throw new Exception("PlayLandThenTapAll pass: " + r.Rejection?.Reason);
            }
            else break;
        }
        return eng.State.Players[player].Mana.Total;
    }

    /// <summary>Advance to <paramref name="targetTurn"/> Main1, playing a land whenever able (to ramp mana).</summary>
    public static void AdvanceRamping(GameEngine eng, int targetTurn, int maxPasses = 1200)
    {
        int n = 0;
        while (n++ < maxPasses)
        {
            if (eng.State.IsGameOver) return;
            AutoHandleNonPriority(eng);
            AutoHandleCombat(eng);
            if (eng.State.TurnNumber >= targetTurn && eng.State.Step == TurnStep.Main1 && eng.Pending is PriorityActionRequest) return;
            if (eng.Pending is PriorityActionRequest pr)
            {
                // Play land if active main and able (ramp), else pass.
                var land = pr.Available.FirstOrDefault(a => a.Type == PriorityActionType.PlayLand);
                if (land != null)
                {
                    var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.PlayLand, land.CardObjectId));
                    if (!r.Ok) throw new Exception("AdvanceRamping play: " + r.Rejection?.Reason);
                }
                else
                {
                    var r = eng.SubmitDecision(new PriorityActionResponse(pr.RequestId, pr.PlayerIndex, PriorityActionType.Pass));
                    if (!r.Ok) throw new Exception("AdvanceRamping pass: " + r.Rejection?.Reason);
                }
            }
            else if (eng.Pending is null) return;
            else throw new Exception($"AdvanceRamping stuck on {eng.Pending.GetType().Name} turn {eng.State.TurnNumber} step {eng.State.Step}");
        }
        throw new Exception("AdvanceRamping: too many passes");
    }

    /// <summary>Pass turns (ramping lands) until <paramref name="player"/> holds <paramref name="count"/> copies of <paramref name="defId"/>.</summary>
    public static void DrawUntilHas(GameEngine eng, int player, string defId, int count = 1, int maxTurns = 20)
    {
        for (int t = 0; t < maxTurns; t++)
        {
            int have = eng.State.Players[player].Hand.Count(id => eng.State.Objects.TryGetValue(id, out var o) && o.DefinitionId == defId);
            if (have >= count) return;
            if (eng.State.IsGameOver) throw new Exception($"DrawUntilHas({defId}): game over with {have}/{count}");
            // Pass to next Main1 for anyone, ramping lands along the way.
            int startTurn = eng.State.TurnNumber;
            AdvanceRamping(eng, startTurn + 2);
        }
        int finalHave = eng.State.Players[player].Hand.Count(id => eng.State.Objects.TryGetValue(id, out var o) && o.DefinitionId == defId);
        throw new Exception($"DrawUntilHas({defId}): only {finalHave}/{count} after {maxTurns} turns");
    }
}

/// <summary>Slice I: answers for the three search decisions. rng null = deterministic (find the first Max eligible cards,
/// keep their order, assign in slot order); else a seeded choice (a count in Min..Max, a random subset and order).</summary>
public static class SearchBot
{
    public static DecisionResponse? Respond(DecisionRequest? req, Random? rng) => req switch
    {
        SearchLibraryRequest s => new SearchLibraryResponse(s.RequestId, s.PlayerIndex, rng == null
            ? s.Eligible.Take(s.Max).ToImmutableArray()
            : s.Eligible.OrderBy(_ => rng.Next()).Take(rng.Next(s.Min, s.Max + 1)).ToImmutableArray()),
        ArrangeLibraryTopRequest a => new ArrangeLibraryTopResponse(a.RequestId, a.PlayerIndex, rng == null ? a.Cards : a.Cards.OrderBy(_ => rng.Next()).ToImmutableArray()),
        AssignFoundCardsRequest f => new AssignFoundCardsResponse(f.RequestId, f.PlayerIndex, rng == null ? f.Cards : f.Cards.OrderBy(_ => rng.Next()).ToImmutableArray()),
        _ => null,
    };
}

