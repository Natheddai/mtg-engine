using System;
using System.Collections.Immutable;
using System.Linq;
// Ward as the triggered ability it is (702.21a), and the payment it shares with "[effect] unless that player pays [cost]" (118.12a).
// Walkthrough: mtg-reviewer notes/ward-walkthrough.md; D94.

namespace MtgEngine;

public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablations (WardTests): the ability's controller is asked instead of the payer; the ward's target is looked up again by
    /// its source instead of its stamped stack id; a decline has no effect; "their Nth spell" is ignored; a copy targets nothing.</summary>
    [Flags] internal enum WardAblation { None = 0, ControllerPays = 1, CounterBySource = 2, DeclineIsFree = 4, NthIgnored = 8, CopyTargetsUnseen = 16 }
    internal WardAblation TestWardAblation { get; set; }

    // ------------------------------------------------------------------ the trigger
    // map: keyword ward
    /// <summary>702.21a, 603.2c: each instance of ward of a permanent that became the target of a spell or ability an opponent of its
    /// controller controls triggers once. The cost, the payer and the spell's or ability's stack id are stamped now (I7): nothing about the
    /// permanent is read again (113.7a; Bronze Guardian, Wizards ruling 2021-04-16).</summary>
    private void QueueWards(GameObject o, CardDefinition def, int byPlayer, int bySeq, int stackId)
    {
        int ctl = Ctl(o, StoredCtl.Protection); // I23
        if (ctl == byPlayer) return;
        foreach (var cost in EffectHooks.WardCosts(o, State, Cards))
        {
            var counter = new AbilityEffect(CardEffect.CounterStackItem, 0, 0, "", null, null, "", Unless: new UnlessPays("triggerPlayer", Mana: cost.ToString()), StackItem: stackId);
            QueueTrigger(ctl, def.Id, o.Id, $"{def.Name} ward {cost}", CardEffect.EffectList, 0, bySeq, EffectHooks.LastKnownOf(o, State, Cards), null,
                pump: new AbilityEffect(CardEffect.EffectList, 0, 0, "", null, null, "", List: ImmutableArray.Create(counter)), eventPlayer: byPlayer);
        }
    }

    // ------------------------------------------------------------------ "unless that player pays"
    /// <summary>118.12a: "[effect] unless that player pays [cost]" is an optional payment by that player; not paid, the effect happens. The
    /// payer is asked (never the ability's controller), also at {0}; one who left (800.4f) or can't pay (118.3) isn't.</summary>
    private bool RunUnless(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        var u = e.Unless!;
        // The spell is already gone: the rules still let the player pay, for nothing. Approved shortcut (user, 2026-12-24; D94) for plain mana
        // ONLY. Any other ward cost (a discard, a sacrifice, life) can matter by itself and must be asked here too (118.12a).
        if (e.Effect == CardEffect.CounterStackItem && u.IsPlainMana && !StackHas(e.StackItem ?? -1)) return RunTail(next, null);
        var cost = u.Generic is { } g ? ManaCost.Zero with { Generic = Math.Max(0, RunAmountNow(run, g)) } : ManaCost.Parse(u.Mana!); // 608.2h: once, now
        int payer = (TestWardAblation & WardAblation.ControllerPays) != 0 ? run.Controller : u.Player switch
        {
            "triggerPlayer" => run.EventPlayer ?? -1,
            _ => throw new InvalidOperationException($"unless '{u.Player}' pays has no reader (the loader should have rejected it)"),
        };
        var st = new PendingEffectChoice(run, e with { Word = cost.ToString() }, next, payer);
        if (payer < 0 || !State.Players[payer].IsAlive || !AffordableWithSources(payer, cost, null)) return RunUnpaid(st);
        _effectChoice = st;
        Pending = new OptionalEffectRequest(NextReq(), payer, run.StackId, 0, UnlessQuestion(run, e, cost)) { Cost = cost };
        return false;
    }

    private string UnlessQuestion(AbilityRun run, AbilityEffect e, ManaCost cost)
    {
        string name = Cards.Get(run.DefId).Name;
        if (e.Effect == CardEffect.CounterStackItem && State.Stack.FirstOrDefault(it => it.StackId == e.StackItem) is { } item)
        {
            string what = Cards.TryGet(item.DefinitionId, out var d) && d != null ? d.Name : item.DefinitionId;
            return $"{name}'s ward: pay {cost}? If you don't, {(item.Kind == StackItemKind.Spell ? what : $"the ability of {what}")} is countered (702.21a).";
        }
        return $"{name}: pay {cost}? If you don't, player {State.Players[run.Controller].Name} draws {(e.Value == 1 ? "a card" : $"{e.Value} cards")} (118.12a).";
    }

    /// <summary>A payment is staged: an effect's own `pay` (E8b), or an "unless that player pays" that was answered yes or is being asked.</summary>
    private static bool IsPayment(AbilityEffect e) => e.Effect == CardEffect.PayMana || e.Unless != null;

    private SubmitResult SubmitUnless(PendingEffectChoice st, OptionalEffectResponse resp)
    {
        _effectChoice = null;
        Pending = null;
        if (resp.Use) AskResolutionPay(st); else RunUnpaid(st);
        return AfterResolutionPay();
    }

    /// <summary>Not paid: the effect happens, unless its ability left the stack with its controller (800.4a).</summary>
    private bool RunUnpaid(PendingEffectChoice st)
    {
        if (!StackHas(st.Run.StackId) || (TestWardAblation & WardAblation.DeclineIsFree) != 0) return RunTail(st.Next, null);
        return RunAbilityEffect(st.Run, st.Effect with { Unless = null, Word = "" }, st.Next);
    }

    /// <summary>701.6a: counter the spell or ability with this stack id, wherever it is on the stack. A spell's card goes to its owner's graveyard
    /// (routed, may pause); an ability or a copy just ceases (707.10a). The countering ability leaves in the same event; it is that ability's
    /// only effect. A spell that can't be countered stays (D106).</summary>
    private bool RunCounterStackItem(AbilityRun run, AbilityEffect e, ReplacementTail next)
    {
        var item = State.Stack.FirstOrDefault(it => it.StackId == e.StackItem);
        if (item != null && (TestWardAblation & WardAblation.CounterBySource) != 0) item = State.Stack.First(it => it.StackId != run.StackId && it.DefinitionId == item.DefinitionId);
        if (item == null || SpellCantBeCountered(item)) return RunTail(next, null); // D106: whatever was asked and not paid, nothing is countered
        var done = new ResolveSpellTail(null, null, "", run.StackId, SpellOutcome.Counter, null, item.StackId);
        if (item.Kind != StackItemKind.Spell) return RunTail(done, null);
        MoveSpellToGraveyardOrCeasePausable(item.SourceObjectId, run.StackId, "countered", done);
        return !Paused();
    }

    /// <summary>800.4a: a player left while "pay this?" or its payment was open. The payer: not paid (800.4f). The ability's controller: the
    /// ability is gone, nothing is paid and nothing happens. Anyone else: the same question unless the sources changed.</summary>
    private bool RecheckUnlessAfterLeave(PendingEffectChoice st, DecisionRequest? asked, int leaver)
    {
        if (leaver == st.Run.Controller || leaver == st.Player)
        {
            _effectChoice = null; Pending = null;
            if (leaver == st.Run.Controller) RunTail(st.Next, null); else RunUnpaid(st);
            return true;
        }
        if (asked is not OptionalEffectRequest) return RecheckResolutionPayAfterLeave(asked);
        if (AffordableWithSources(st.Player, ManaCost.Parse(st.Effect.Word), null)) { Pending = asked; return false; }
        _effectChoice = null; Pending = null;
        RunUnpaid(st);
        return true;
    }

    // ------------------------------------------------------------------ "their first [spell] each turn"
    /// <summary>Whether the spell just cast is its caster's Nth this turn among those matching the trigger's source. Counted from the caster's
    /// spells of the whole turn, so one cast before the watcher arrived, or countered since, counts (Esper Sentinel, Wizards ruling 2021-06-18).</summary>
    private bool IsNthThisTurn(TriggerDef tr, Selector source, int caster, SelectorContext ctx)
        => tr.Nth <= 0 || (TestWardAblation & WardAblation.NthIgnored) != 0
           || (State.Players[caster].SpellIdsCastThisTurn ?? ImmutableList<string>.Empty)
               .Count(id => Selectors.Matches(source, CastSpellCandidate(new SpellCastEvent(0, 0, caster, id, -1, ImmutableArray<Target>.Empty)), ctx)) == tr.Nth;
}
