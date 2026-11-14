# Second opinion — DSL v0.6 design (compositional abilities + attachments)

Reviewed: `2026-11-14-v06-design.md` (base `89a2ad2`), `INVARIANTS.md`, `ARCHITECTURE.md`, every file in `engine-excerpts/`, `ranking.json`. Rules text: I read the 2026-06-19 Comprehensive Rules (the same PDF the designer used) for every rule I cite below, and the per-set rules-change bulletins between November 2025 and June 2026 (sources at the end). **Verified** = I read it in the code, the design text or the rules text. **Suspected** = reasoned, not seen.

## Summary for the person running the project

The design's direction holds up. The attachment model (one field on the attached object, cleaned up by state-based actions), the decision not to route attaching through the replacement engine, and putting activated abilities first are all sound, and I agree with most of the designer's answers. The problems sit underneath:

1. **The design says "no new pause shape", but an Aura spell entering the battlefield loses its host on the 616.1 pause path.** The code that resumes a paused move rebuilds the entering object from a fixed list of fields, and the host isn't one of them.
2. **Invariant I21 as worded would make the engine loop forever** for any type- or control-changing static that filters on types or controller. Slice A applies that rule to *existing* cards.
3. **Two places in the schema let a static read layer-7 power to compute a layer-7 bonus.** The design forbids that cycle in one position and allows it in another.
4. **"Until end of turn" effects (slice B's pump, gain control) can't reuse today's continuous-effect entries.** Those entries switch off when the source leaves the battlefield and re-pick the affected creatures on every read. The rules lock the affected set at resolution (611.2c).
5. **The layer change touches more than the "two call sites" the design lists.** If only those two change, Equipment bonuses are ordered wrongly in some cases and keyword grants ignore 613.7e.
6. **Living weapon and reconfigure expand into fields the public schema doesn't have.** So "equip is not special" is not yet true.

On the slice order: activated abilities first is right. The 303.4f host-choice slice (D3) should be parked, because no card in the corpus reaches it. The measured unlock curve argues for doing "enters tapped unless" lands (slice C) before selector-scoped triggers (slice E).

---

## A. Findings, ranked

### 1. An Aura that enters through a 616.1 pause loses its host — High, Verified

**Where.** Design §6.2 ("Aura entering attached is not a separate event: the host rides on `ObjectMovedZoneEvent.NewObject.AttachedTo`"), §6.6 (608.3c resolve), §7.3 ("None [new pause/resume shapes] in D1/D2"). Code: `Engine-excerpts.cs` lines 49-52 (`MoveResume` construction) and 157-167 (`MoveZone`).

**What goes wrong.** When two or more replacement effects apply to a move, `AppendReplaced` doesn't store the proposed object. It stores selected fields in `MoveResume`: zone, controller, tapped, library-top, copy intent, entry counters. The resume path builds a new object from those fields. `AttachedTo` is not among them, so after the player orders the replacements, the Aura enters attached to nothing. The new state-based action (704.5m) then puts it into the graveyard. `MoveZone` has no host parameter either: it builds the new object from a fixed argument list (line 164-165).

**When.** An Aura spell resolves (608.3c) while two or more zone-change replacements apply to that move. That can happen in D1, not only in D3. Slice C makes it common, because "enters with counters" and similar entry replacements become candidates on every permanent that enters.

**Related, same slice.** The design puts "clear `NewObject.AttachedTo` if a replacement redirects the move away from the battlefield" in D3 (§7.2, last bullet). It's needed in D1. Without it, an Aura spell redirected to exile becomes an exiled card with a live host pointer. `HostOf` checks only the *host's* zone, not the attachment's.

**Smallest fix.** Treat the host as one more staged input on `MoveResume`, like `postEnterCounters`. Per I18, re-derive it at resume from the stack item's target, not from a value captured before the choice. Move the redirect-clearing line into D1. Add to `ValidateState`: "`AttachedTo != null` ⇒ the object is on the battlefield". Add a D1 test: an Aura cast with two zone-change replacements in play, both orders, and the Aura must end attached. Correct §7.3 to say D1 adds a field to an existing pause shape.

### 2. I21 as worded makes same-layer selectors loop forever, and slice A applies it to existing cards — High, Verified

**Where.** Design §3.1 last paragraph and §7.5 I21: `Selectors.Matches` "reads characteristics only through `EffectHooks` derived getters (`DerivedTypes`, `DerivedController`, `LayeredPT`...)". §8 slice A: "`Selectors` module (pure, used by *existing* target/team paths)". Code: `Effects.cs` 228-233 and 276-289.

**What goes wrong.** Today's layer code avoids loops by *passing in* the characteristics as of the right layer. `EntryAppliesTo` hands `TeamMatches` the printed types for layers ≤4 and the controller from before layer 2 (lines 231-232). `DerivedTypes` threads its accumulating `types` list into each check (line 284). If `Selectors.Matches` instead calls `DerivedTypes(candidate)` while evaluating a layer-4 entry, the call chain repeats forever: `DerivedTypes` → `LayerEntriesFor(…, 4)` → `EntryAppliesTo` → `Selectors.Matches` → `DerivedTypes` again. The same happens in layer 2 with `DerivedController`. The engine would crash with a stack overflow, which I15 forbids.

**When.** Any type-changing static whose affected set filters on type or controller, such as today's `changeTypes` statics on the `creaturesYouControl` team, once slice A routes `TeamMatches` through `Selectors`. Any control-changing static that filters on controller. The design's "static-position selectors cannot read a later layer" doesn't help: the loop is a read of the *same* layer.

**Also.** `TeamMatches` compares against the source's *stored* controller (`src.ControllerIndex`, line 204-205), not its derived one. A lowered `controller:"you"` selector must keep that behaviour, or use "the source's controller as of the previous layer". Switching it to `DerivedController(src)` re-creates the loop in layer 2.

**Smallest fix.** Reword I21: "a selector evaluated for a layer-N entry receives a characteristics view (controller, types, P/T) computed up to the point layer N needs, and never calls the global derived getters". Make that view an explicit parameter of `Matches`, as `TeamMatches` already takes `controller` and `types`. The IL check then asserts that `Selectors` calls no `EffectHooks.Derived*` and no `LayeredPT`, which is the opposite of what I21 says today.

### 3. A "count" amount inside a static can read power, which is a layer-7 cycle the design forbids elsewhere — High, Verified (from the design text)

**Where.** §3.1: "`stats` is legal in `target` and `count`, **illegal in `staticAffected`** (a layer-6 effect filtering on power reads layer-7 output: a dependency cycle risk, 613.8)". §3.2 and §4 template 7: a `count` inside a static "re-evaluates continuously".

**What goes wrong.** The schema allows `{"static":"modifyPT","affected":{"relation":"host"},"power":{"kind":"count","of":{…,"stats":[{"stat":"power",…}]}}}`: "equipped creature gets +1/+1 for each creature you control with power 4 or greater". Computing the host's power needs the count. The count needs every candidate's power, including the host's. The host's power needs the count again, and the engine loops forever. This is exactly the cycle the design rejects for `staticAffected`, reached through a different position.

**Smallest fix.** Split the `count` position into `effectCount` (resolution-time, may read stats) and `staticCount` (live, may not read `stats`), using the same table-driven rule that already covers `staticAffected`. Add a grid-ablation test to show the static form rejects with cause `Position`.

### 4. Resolution-created continuous effects can't reuse today's continuous-effect entries (611.2c) — High, Verified

**Where.** §2 table and §8 slice B list `pump-temp`, `gain-control` and `tap-untap` among B's nodes. §3.1's positions are `target`, `count`, `staticAffected`, `triggerSource`, `costObject` and `attachment`; none of them holds a set fixed at resolution. Code: `Effects.cs` 217-222 (`EntryAppliesTo`) and `Objects.cs` 116-135 (`ContinuousEffectEntry`).

**What goes wrong.** Every continuous effect today is a `ContinuousEffectEntry` that (a) applies only while its source is on the battlefield (line 220) and (b) re-matches its team on every read (line 222). That's correct for static abilities. For an effect from a resolving spell or ability, CR 611.2c (verified, 2026 text) says that when the effect changes characteristics or control, the affected set is fixed when the effect begins. If B reuses the entry:
- "Creatures you control get +1/+1 until end of turn" also pumps creatures that enter later. That's wrong.
- The same pump from an instant stops immediately, because the instant is no longer on the battlefield.
- "Equipped creature gets +2/+0 until end of turn" (an Equipment's activated ability) moves to the new host when the Equipment is re-equipped. Per 611.2c it should stay with the creature it applied to.
- §6.4's "effective timestamp = max(entry.Timestamp, source.AttachTimestamp)" would also re-timestamp such an effect whenever its Equipment source re-attaches. 613.7b (as quoted in design §0) gives a resolution-created effect the timestamp of its creation.

**Smallest fix.** In slice A, add a `resolutionAffected` position whose selector is evaluated once, with the result stored as an explicit object-id list in the logged entry. Give entries an origin flag (static ability vs resolution). Gate the "source on battlefield" check and the 613.7e `max` rule on that flag. This is schema and table work for A, so B doesn't have to bend the layer module later.

### 5. The layer change touches more than the two sites the design lists — Medium-High, Verified

**Where.** §6.4 ("Two call sites change (`LayerEntriesFor` sort key and the `DependencyOrder` input)"; "A `host` match reads neither controller nor types, so it adds no edge"). Code: `Effects.cs` 246-251, 312, 331.

**What I agree with.** The `DependencyOrder` function itself needs no change, and neither does `LayerOf`. Equipment and Aura bonuses keep their existing layers. Attachment *legality* is checked only by state-based actions, outside layer evaluation, so there is no cycle. Reading `AttachedTo` inside a layer (`relation:host`, reconfigure's `while attached`) reads stored state, not a derived value, so it can't loop either.

**What's missing.**
- **The code that builds `LayerOpKey`, not `DependencyOrder`, decides the edges.** Line 248 sets `ReadsController` to true for every team except `eachCreature`. Line 249 sets `ReadsTypes` to true unconditionally (`TeamNeedsCreature` returns `true`). A `relation:host` entry built by today's code is therefore flagged as reading both. In layers 2 and 4 it then gets ordered *after* every creature-type writer, regardless of timestamp. A host-affected type change such as reconfigure's own "not a creature while attached" then applies in the wrong order relative to other type-changers. The fix: derive `ReadsController`/`ReadsTypes` from the selector's fields, and make `relation:host` set both false.
- **A third timestamp reader.** `EffectiveKeywords` sorts layer-6 operations by `e.Timestamp` (line 331) and groups same-application grants by `SourceObjectId#Timestamp` (line 312). Without the effective timestamp there, 613.7e is ignored for keyword grants and removals. Example: an Equipment granting flying is moved to a creature after a "creatures lose flying" effect began. 613.7e gives the Equipment the later timestamp, so the creature should fly. The engine would say it doesn't. Keep the grouping key on the original timestamp, which still identifies the application, and sort on the effective one.
- §7.4's evidence plan ("`DependencyOrder` output identical before/after") would pass while both bugs are present, because the function isn't what changes. Make the test compare `LayerEntriesFor` order, and add a 613.7e keyword case beside A46/A48.

### 6. Living weapon and reconfigure expand into fields the public schema doesn't have — Medium-High, Verified (from the design text and the vocabulary excerpt)

**Where.** §3.6, §5.3 (keywords must expand "to abilities that satisfy the above"), §3.1 field list, §3.5 activated row. `Dsl-DslVocabulary…cs` line 31 (`EffectsPerAbility`).

**What goes wrong.** "Equip is not special" depends on every expansion being made only of public, table-listed parts. Three of the expansions aren't:
- **Living weapon** attaches `to:{the created token}`. No selector field in §3.1 means "the object the previous effect created". The ability also has two effects (create, then attach), while `EffectsPerAbility` allows 1 for triggers. Either the loader gains a private field or limit, which the manifest wouldn't show and the compiler's oracle port couldn't reproduce, or the expansion fails its own validation.
- **Reconfigure's unattach ability** is "activate only if attached" (702.151a; the 2026 text says so). The activated-ability fields in §3.5 are `costs`, `timing`, `limit` and `zone`; there is no activation condition.
- More generally, abilities that refer back to "it" (an object the same ability moved or created) recur in the corpus ("search for an Equipment, put it onto the battlefield, then attach it"). A selector with no back-reference forces per-keyword special cases.

**Smallest fix.** Add two closed, table-listed parts:
- a selector field `ref ∈ {createdByPreviousEffect, movedByPreviousEffect}`, legal only in later effects of the same ability;
- an `activateIf` condition position for activated abilities.

Allow `maxEffects ≥ 2` for the ability kinds the expansions use. Add a table self-consistency test: every `KeywordExpansions` template must pass the same manifest oracle as a hand-written card.

### 7. §5.3–5.4: exact support stays closed only if constraints are data, not named code — Medium, Verified (from the design text)

**The designer's question.** Is "exact support = a pure function of the manifest + a closed predicate list" closeable?

**My answer.** Not as written, for two reasons.
- **The formula quantifies per ability, but some of the design's own rules are about the whole card.** "`relation:host` is legal only in … effects of attachments" (§3.1), `equip` only on an Equipment, `enchant` only on an Aura, living weapon only on an Equipment. None of these can be checked inside "for every ability a". So the first constraints written will already need card-level scope, which the formula doesn't have.
- **Each constraint ships as "a one-line normative meaning and the engine predicate name".** The compiler has to re-implement each one in Python from that line. That is how the compiler's hand-written `engine_check.py` drifted from the loader (the earlier audit's finding 1). Every new constraint is one more hand port, so yes, `constraints` grows into a second loader.

**Cheapest invariant that keeps it small.** Constraints are *data* in a tiny closed grammar, for example:
- `implies(slotA ∈ X, slotB ∈ Y)`
- `forbids(slotA ∈ X, slotB ∈ Y)`
- `cardHas(type/subtype ∈ Z)`, with scope `ability|card`

The oracle evaluates the grammar and contains **no constraint names** (a test greps the oracle source for every name in `Constraints` and fails on a hit). A predicate that can't be written in the grammar is a schema change that needs a walkthrough, not a new entry. That keeps "a pure function of the manifest" literally true.

**On the proof (§5.4).** The grid, all-pairs and seeded random layers are good, and exporting `RejectionCauses` (ask #3) is right. But the oracle is written by the same builder who wrote the loader, so its independence is nominal. The real second implementation is the compiler's port. The cheapest independent check is compiler CI running its ported oracle over its own output and comparing the verdicts with the engine's `check-card`.

### 8. Free-text subtypes produce silent no-ops (I9) — Medium, Verified (from the design text)

**Where.** §3.1: "`subtypes` free strings (validated only as non-empty; the engine does not own the subtype list)".

**What goes wrong.** I9 says "never a silent no-op". A compiler output of `"subtypes":["Dwarves"]` (the plural), `"dwarf"` (lower case) or a typo loads as supported and matches nothing. "Other Dwarves you control get +1/+0" would then do nothing, with no error anywhere. This is directly relevant to a Dwarves deck.

**Smallest fix.** Make subtypes a closed table: the CR 205.3 lists, exported in the manifest. Unknown subtypes are rejected with cause `Vocabulary`. Matching becomes an exact comparison against that table.

### 9. State-based actions: the engine does one *action* per pass, so the position of the new attachment check matters — Medium, Verified

**The designer's question.** §6.3 keeps the existing pass, while 704.3 says all applicable actions happen at once (verified in the 2026 text). Is the difference observable for attachments?

**What the code does.** `RunSbaOnce` performs **one action and returns** (`Engine-excerpts.cs` 266-338). Each 704.5f/g/j branch moves a single object and returns `true`. The design says it "does one *class* per call", which understates the gap. §6.3 also calls the new pass "evaluated simultaneously" while keeping this loop; the two statements contradict each other.

**When it's observable with attachments.**
- **Aura that gives -1/-1, illegal at the same moment its host is at 0 toughness.** For example, "Enchant creature you control" after the host changed control. Per 704.3 both happen: the creature dies and the Aura goes to the graveyard. If the attachment check runs *first*, the Aura leaves, the host's toughness goes back to 1 and the host survives. That is a wrong outcome.
- **Look-back triggers (603.10a).** "When enchanted creature dies, …" on an Aura works only if the host is moved while the Aura is still on the battlefield.
- If the attachment check runs *after* 704.5f/g/j, the end states match the rules in every case I could construct. The log differs: the Aura is recorded as leaving because it's "attached to nothing" rather than "illegal". That's cosmetic.
- Not attachment-specific, but the same mechanism: two creatures with lethal damage, one of which gives the other -2/-2, die one after the other in the engine. The second can survive. Per 704.3 both die.

**Smallest fix.** Place the 704.5m/n/p checks after 704.5f/g/j in `RunSbaOnce`, and say so in the design. Add the -1/-1 Aura scenario as a test. Note the general one-action-per-pass divergence in DECISIONS as a known approximation, separate from attachments.

### 10. Look-back for "equipped / enchanted creature dies" — Medium; Verified gap, Suspected impact

**Where.** §6.1 ("leaves-the-battlefield triggers still see the old relation through last-known information"), §7.5 I20 ("`AttachedTo` never read without `HostOf`"). Code: `Objects.cs` 60-70 (`LastKnownInfo` has no attachment data).

**What goes wrong.** "Whenever equipped creature dies, …" (Skullclamp-style) is a leaves-the-battlefield trigger, and 603.10a makes it look back to just before the event. After the host moves:
- `HostOf(equipment)` is null, by design.
- I20 forbids reading the raw dangling id.
- The host's last-known information doesn't record what was attached.

So the trigger has nothing it's allowed to read. The design's sentence assumes an LKI field that doesn't exist. If the Equipment and the creature leave together (a sweeper destroying artifacts and creatures), the Equipment may already be a new graveyard object when the creature's move is examined. The trigger then depends on move order, while the rules say it triggers. This last part is Suspected: I couldn't see how mass moves are sequenced.

**Smallest fix.** Add an `Attachments` list (attachment ids and definition ids) to `LastKnownInfo`, filled when the host moves. For mass moves, compute every object's LKI before the first move. Trigger detection reads LKI, never `HostOf`. This lands with slice E, but the LKI field belongs in D1 so the log format changes once.

### 11. §6.1 dangling host id vs eager clearing — Medium (agree, with three conditions), Verified

**I agree** with keeping the host on the attachment and leaving the id dangling. Eager clearing would mean the applier for a zone-change event edits objects the event doesn't name. That breaks the spirit of I3/I4 ("events are facts with explicit object IDs"; "the applier consults no rules logic"). The alternative is a separate logged event with no rule behind it. Ids are never reused (`NextObjectId`), so a dangling id can't alias a new object.

**Conditions.**
- **Define "attached" once, as `HostOf != null`, everywhere**: `selfState`, the selector `state` values, reconfigure's `while attached` and 704.5m's "not attached". CR 701.3d (2026 text) says an attachment becomes unattached when the object it's attached to leaves the battlefield. So `HostOf`-null is the rules-correct meaning, and reconfigure's Equipment is a creature again at once.
- **Don't log a 704.5n unattach for Equipment whose host left.** 704.5n covers Equipment attached to an *illegal permanent or a player*. An Equipment whose host left is already unattached under 701.3d. Either leave the dangling id alone (harmless if every reader uses `HostOf`) or log the clearing with the honest reason "host left (701.3d)". §6.3 as written would stamp a rule that didn't apply.
- **Pin I20's "never read raw" in IL**, as I6/I19 are. Allowlist `HostOf`, the event applier, serialization, `ValidateState` and the LKI builder from finding 10.

### 12. §7.2's declared approximation is acceptable only while the gate holds — Medium, Verified (CR)

**The designer's claim.** Choosing the Aura's host before replacement ordering "changes only how much the chooser knows; neither changes legality or outcome".

**Why it's false in one case.** 303.4f (2026 text) says the *player the Aura enters under the control of* chooses. 616.1b (control-changing entry replacements) is applied before the other kinds. If such a replacement applies, the engine asks the wrong player. For "Enchant creature you control" Auras, the set of legal hosts also changes. Likewise, if a replacement redirects the move, the choice is wasted (the design says this).

**My position.** Accept the approximation, because the §6.6 gate keeps 303.4f unreachable and the engine has no control-changing entry replacement today. When D3 lifts the gate, add a runtime check: if any applied replacement changed the entering controller or the destination, fail loudly (I15's internal-error class) rather than commit a choice made by the wrong player.

**Extend the gate.** It covers "effects whose destination is the battlefield and whose selector can match an Aura". It must also cover `createToken` of an Aura token (Role tokens are Aura tokens; 704.5y in the 2026 text) and copy effects, which §10 already mentions.

### 13. Slice B needs an ability index in the decision protocol — Medium, Verified

**Where.** `Decisions.cs` 33-37 and 97: `AvailableAction(Type, CardObjectId, DefinitionId)` and `PriorityActionResponse(…, Action, CardObjectId)`. `TargetSelectionRequest` carries a `HandCardId`. `StackItem` (`Objects.cs` 38-53) carries a single `CardEffect` and `EffectValue`.

**What goes wrong.** 702.6d allows several equip abilities on one Equipment (Blackblade has two, and T0024 is one of them). Reconfigure is two activated abilities. Neither the offered action nor the response can say *which* ability. Target selection for an ability whose source is on the battlefield doesn't fit a request keyed to a card in hand. And a stack item with one effect can't hold living weapon's create-then-attach.

**Smallest fix.** State it in B's walkthrough: add an ability index to the available action, the response and `StackItem`. Add either a target request for abilities or a generalized source field. Give the stack item an effect list. The fuzz harness needs the matching handlers (§1 point 9 already notes this).

### 14. §8 slice order — Medium (judgement); measurement Verified

**B first.** Agree. Equip is an activated ability, and nothing for Equipment works without B.

**D3 (the 303.4f host choice) should be parked.** It is the *only* slice with zero corpus yield (§7.2: "none in the 779-card corpus"; §8: "A29, A30, A32 only"). The §6.6 gate already keeps it safe. Schedule it when a node first needs it.

**C (enters tapped / with counters) before E (selector-scoped triggers).**
- The greedy unlock curve in `ranking.json` picks `replacement` 1st and `land-extra` 3rd, because they unlock whole cards earliest. It picks `activated` 34th and `keyword:equip` 50th. The design's ordering reasons use *demand* (how many cards mention a concept), not the unlock curve, which is the measure of "which cards become playable".
- In a red-white deck, most non-basic dual lands are conditional or optional: lands that check for a basic type, lands that enter untapped only early in the game, lands that let you pay 2 life to enter untapped, lands that let you reveal a card. Their entry rules all need C. The tapped-unless condition depends on C, and painlands need B's mana ability with damage. The unconditional `EntersTapped` flag covers none of them.
- An unsupported land can't be played, which damages a deck more than an unsupported spell that simply isn't cast.
- I'd keep C after D2, so B's new stack path is proven before the replacement engine is touched. But I'd move it ahead of E, or settle the order with the card-to-template map (ask #2) before E starts.

**"Enters tapped" via the definition flag in the meantime — Suspected.** It isn't wrong today in any case I can see. But it is passed as a `tapped` argument by whoever calls `MoveZone` (line 157), so it's only right if *every* path onto the battlefield sets it. 614.12 (2026 text) gives the example of a creature with "enters tapped" entering tapped from a graveyard. Two cases worth checking, which I couldn't see in the excerpts:
- a land put onto the battlefield by an effect rather than played;
- a copy entering as a copy of an enters-tapped permanent (614.12 evaluates the permanent "as it would exist", which includes copy effects).

### 15. CR checks — Low; Verified unless noted

- **702.151c–e don't exist** in the 2026-06-19 text: rule 702.151 runs a–b, and the next rule is 702.152. Stop waiting on them. Reconfigure is fully described by 702.151a–b plus **301.5c**, which says an Equipment that's also a creature can't equip a creature *unless it has reconfigure*. The attach-legality check in §6.5 and §6.3 must honour that exception.
- **The 614.15 / 616.1a uncertainty is resolved.** 614.15 defines self-replacement effects as effects of a *resolving spell or ability* that replace part of its own effect. 616.1a refers to 614.15. A permanent's own "enters tapped" or "enters with counters" is therefore an ordinary replacement chosen under 616.1e. The affected player orders it like any other, after any 616.1b–d effects. So slice C's both-orders tests are needed, as the designer assumed.
- **"Enters with counters" counts as putting counters on** (122.6, 2026 text). Counter-modifying replacements (Hardened Scales and doublers, scenarios R15/R16/R19) therefore apply both to counters placed on entry and to counters placed later. Placing counters is a direct `Append` today and not one of the four routed event kinds. Slice C will need either a fifth routed family, or to confine itself to entry counters. That touches I6's list and its IL pin. Better known now than discovered in C's walkthrough. Suspected scope.
- **301.5e** describes an Equipment entering *attached to something it can't equip* (and tokens). It doesn't say every Equipment enters unattached. §6.7 over-generalizes it. No current node puts an Equipment onto the battlefield attached, so this is low.
- **603.10a, 611.2c, 613.7e, 701.3a–d, 704.3 and 704.5m/n/p** match the design's paraphrases in the 2026 text. 704.5m/n/p keep the same letters.

### 16. Rules-version drift (2025-11-07 pin vs 2026-06-19 text) — Low, Verified as far as public sources go

- I read the rules-change bulletins for each update between November 2025 and June 2026: Avatar, Lorwyn Eclipsed, Teenage Mutant Ninja Turtles, Secrets of Strixhaven and Marvel Super Heroes. **None changes** 301.5, 303.4, 603.10 (Strixhaven's change there is non-functional), 608.2, 611.2, 613, 614, 616, 701.3, 702.6, 702.92, 702.151, 704.3 or 704.5. Nothing in this design depends on a rule that differs between the two texts. These bulletins are unofficial (a judge's blog), and I read summaries, not a full diff.
- **The pin date itself looks wrong.** I found Comprehensive Rules versions dated 2025-07-25 and 2025-11-14 (the Avatar update), but none dated 2025-11-07. That date matches the Avatar *deck checklist*, not a rules document. Ask which file `RulesVersion` actually reflects. It matters for one unrelated rule: the Avatar update changed **702.2c (deathtouch)** functionally, and per the bulletin it now interacts differently with trample and excess damage. Equipment that grants deathtouch (Basilisk Collar-style) plus trample is an equipment-deck interaction. I'm unsure of the exact new wording, so don't act on my summary: read 702.2c in both texts.

### 17. A manifest key the loader doesn't read — Low, Verified (from the design text)

**Where.** §3.2 and §5.2: `amount.kinds.<k>.evaluatedAt` "listed in the manifest".

**What goes wrong.** I12 says every manifest key is a table the loader reads. When an amount is evaluated is a runtime behaviour. Unless the *evaluator* reads that same table to decide when to evaluate, the key is documentation that no test can check, which is the kind of key I12 exists to prevent.

**Smallest fix.** The evaluator dispatches on `AmountKinds[k].EvaluatedAt`, so the manifest is generated from what runs.

---

## B. Direct answers to the designer's asks (§11)

| Ask | My answer |
|---|---|
| §5.3–5.4 closeable? | Not as written: some rules are card-level, and constraints ship as prose. Closeable if constraints are data in a closed grammar and the oracle names none of them (finding 7). |
| §6.1 dangling vs eager | **Agree** with the dangling id, on three conditions: "attached" means `HostOf != null`; no 704.5n event for a host that left; an IL pin (finding 11). Add attachments to LKI for look-back (finding 10). |
| §6.4 no edit to `LayerOf`/`DependencyOrder`; legality outside layers | **Agree** on both functions and on legality. **Disagree** that the change is two call sites: the `LayerOpKey` builder and `EffectiveKeywords` also change (finding 5). |
| §7.1 attach as a direct append | **Agree.** No replacement effect in the rules modifies "becomes attached", and attaching has no instead-emission, so there's no chain to terminate. The I20 pin is the right guard. Caveat: "put it onto the battlefield, then attach it" composites will need a tail after a pausable move, and the schema needs a back-reference field for "it" (finding 6). |
| §7.2 approximation | **Acceptable while gated.** The claim "doesn't change legality or outcome" is false under 616.1b control-changing replacements; add a loud runtime check when D3 lifts the gate (finding 12). |
| §8 C last; enters-tapped flag | **Disagree on C last** for the stated goal; it belongs before E, after D2. Park D3. The flag is safe only if every route onto the battlefield sets it; check the call sites (finding 14). |
| Reviewer ask #3 (export `RejectionCauses`) | Yes. |
| Reviewer ask #1 (move the pin) | No attachment-relevant differences found (finding 16); check which document the pin actually is first. |

## C. Where a future slice will be forced to break an invariant

- **B → I2/I11 and the layer module.** "Until end of turn" effects without a resolution-fixed position (finding 4): B would have to special-case `ContinuousEffectEntry` inside `EffectHooks`.
- **E → I20.** "Equipped creature dies" triggers without attachments in LKI (finding 10): E would have to read the raw `AttachedTo` that I20 forbids.
- **C → I6.** Counter-modifying replacements need a routed counters event (finding 15).
- **A → I15.** A literal I21 causes a stack overflow (finding 2).
- **Keywords → I12.** Living weapon and reconfigure need fields the manifest doesn't list (finding 6).
- **I19 → living weapon.** If token creation is ever routed (token doubling), "attach to the created token" becomes ambiguous with two tokens. Note it in I19's "re-prove" list.

## D. Sources (rules text)

- Comprehensive Rules, effective 2026-06-19: https://media.wizards.com/2026/downloads/MagicCompRules%2020260619.pdf
- Unofficial rules-change bulletins (The Name of the Rule, magicjudges.org):
  - Avatar: https://blogs.magicjudges.org/nametherule/tla-uub/
  - Lorwyn Eclipsed: https://blogs.magicjudges.org/nametherule/?p=1939
  - Teenage Mutant Ninja Turtles: https://blogs.magicjudges.org/nametherule/?p=2229
  - Secrets of Strixhaven: https://blogs.magicjudges.org/nametherule/uub-sos/
  - Marvel Super Heroes: https://blogs.magicjudges.org/nametherule/uub-msh/
- Rules version list: https://blogs.magicjudges.org/translatedrules/category/cr/?lang=en
