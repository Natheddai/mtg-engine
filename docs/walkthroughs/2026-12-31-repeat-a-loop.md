# Walkthrough: repeat a loop N times (733.2)

For `ENGINE-2026-12-31-repeat-a-loop.md`. Written from engine 0.3.89 by the reviewer of that version. Nothing here was built; the times were measured. Names are proposals.

## 1. Why play the rounds and not compute them
Adding "500 times +1 life" is fast and wrong as soon as something looks at the total on the way: a trigger at 50 life, a tenth creature, a doubler, the ceiling of one billion, an empty library. Proving that nothing looks means reading every effect in the game. Playing each round through the ordinary code can't be wrong in that way, and it leaves the log and the replay (I3, I4) as they are. The price is time, so N stops at 10,000. A player can propose again.

Measured today, four seats, one pump ability each round, answered by hand: 2.1 to 2.4 ms and 14 events a round (5 of them `DecisionLoggedEvent`), about 6 KB kept; 3 to 4 ms once 300 to 600 "until end of turn" effects have piled up. With 1,000 Treasures in play: 270 ms a round, nearly all of it building the list of offers five times. So a pass inside a run must not build offers (§5).

## 2. Finding the round
- `_marks`, engine memory: at each accepted `PriorityActionResponse`, (log index, `State`, player). States are immutable and share structure, so a mark is a reference. Cleared when the step, turn or combat phase changes; the last 64 are kept. `SandboxFieldTable` names it ("fresh").
- Two places are the same when turn, step, combat phase and priority player are equal and the stack holds the same items from bottom to top: kind, definition, controller, ability index or trigger name. Ids, targets and numbers don't count.
- Candidates: the proposer's earlier marks at the same place as now, newest first, at most 20. The stretch of the log in between is the round: its `DecisionLoggedEvent`s in order, each with the place where it was made.
- Left out: a stretch that the ruling's point 7 excludes. Read it from the events (die, shuffle, random choice, scry, look, search) and from any answered request of another player that isn't a priority pass.
- The shortest candidate is often not the loop. After "tap a land, pump", the last stretch is only "pump", which can't be paid for again. So each candidate is tried for three rounds in a sandbox, and only those that go through are told.

## 3. The same choice again
A recorded answer names object ids, and a later round may have other objects. For each id in the answer, in this order:
1. **Made in this round:** it was the k-th object created since its round began; take the k-th of the round being played.
2. **The same object,** if the request lists it.
3. **What it became:** follow the zone changes old id to new id from the log (400.7); take the newest if the request lists it. That is the creature that dies and returns.
4. **One just like it:** same definition, controller, zone, tapped or not, and counters; the lowest id. That is the next Treasure of ten.
5. None: the run ends before this choice, and the proposer is asked as usual.

Stack ids follow rule 1. Option numbers (modes, orders, mana colours) stay the same when the request has the same options after this renaming; otherwise the run ends. X, yes or no and words stay as they were. A payment uses the same sources by the rules above, never the engine's suggestion, because that could tap something the player is keeping.

## 4. The proposal
- `PriorityActionType.ProposeLoop`, last in the enum, with `Loop` (the mark's log index) and `Times`. It is never in `Available`, so no bot picks it and no log of an ordinary game changes. Refused with a reason (I15) when the round isn't one that `PreviewLoop` tells.
- `LoopProposedEvent(Seq, Player, From, Times)`, no change of state. `_loop` staging: round, times, end, seats still to ask. `OpenStaging` names it, so no preview starts in between.
- `LoopAnswerRequest` to each living seat in turn order after the proposer: `Proposer`, `Times`, `Steps` (sentences, from the lines the stack and the choices already have), `PerRound`, `Places`, `End` (round and place now proposed). `Suggested`: accept. `Places` are those of one round at which this seat gets priority, each with its line: "Blood Artist's trigger is on the stack".
- `LoopAnswerResponse`: accept, or round and place, which must be before `End`. It becomes the new `End`; the answers are public (733.2b) and logged.
- A player who leaves while asked: `LeavePlayer` drops `_loop`, logs the end, and the proposer has priority again.

## 5. The run
- One loop, not recursion: in `AutoAdvance`, where `EmitPriorityRequest` would be called, ask `LoopStep()` first. It returns false when no run is on.
- It compares the place with the recorded one. Different: end the run, then the ordinary request.
- Another seat, or the proposer where they passed: if this is `End`, end the run with this seat to act; else append `PriorityPassedEvent` and go on. No request and no offers are built.
- The proposer where they acted: build the ordinary request, rename the recorded answer, call the ordinary `SubmitPriority`. The requests that follow (targets, payment, modes, order of triggers) are answered the same way from the record. A request of another kind, or for another player, ends the run and stays pending.
- `AutoAdvance` counts to 5,000 and then throws. A run is longer, so the count starts again at each round.
- **Log (I8):** the run's own choices are logged like any other, because `PublicChoicesAfter` and replays by answers read them. Passes are not: the accepted proposal is that decision, and `PriorityPassedEvent` is the fact. Say so in I8.
- After a shortened end the seat gets the ordinary request with `MustAct = true`. A pass is refused while any other action is on offer; with nothing else on offer it is allowed, so that nobody is stuck. The flag ends with the answer.

## 6. The preview
`PlayerSeat.PreviewLoop()`: the candidates, each with `Steps`, `PerRound` (for each seat: life, cards drawn, counters, mana left over, and permanents by name) and `Steady` (three rounds changed the same numbers by the same amounts). It runs on the sandbox of `EnginePreview.cs`, which already hides what the seat may not see. Two things to change there: the sandbox drops triggers that read hidden cards, and a round with one is then not offered; and it never begins a cast or activation, which a loop run must, with the recorded answers instead of the defaults.

## 7. What the page gets
- After any action: `PreviewLoop()` when the player opens "Repeat", not at every view.
- One new action to send, one new request to answer (bots: `Suggested`, which accepts), `MustAct` on a priority request, two events for the history.
- The last answer runs all the rounds in one call, up to some seconds for 10,000. Show that it is working.

## 8. Check first
1. That a payment can always be renamed: `ManaSourcesResponse`, `AbilityManaPaymentResponse` and `ManaPaymentResponse` name their sources differently.
2. That `State` in a mark is the one at the question, not after its answer.
3. That the order of a group of triggers (`TriggerOrderRequest`) is the same after renaming when two triggers are alike.
4. What 64 kept states cost in memory with 3,000 tokens.

**Test loops.** Almost no supported card makes a real loop yet: nothing supported untaps a creature again and again or returns itself. Use made-up cards as `InsteadChainTests` does, and real ones for plain repeats: Wall of Blood ("Pay 1 life: +1/+1"), Treasures, Flowstone Hellion ("{0}: +1/-1"), which dies of its own loop.
