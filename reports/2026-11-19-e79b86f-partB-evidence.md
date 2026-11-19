# D1 Part B evidence (for the reviewer's re-baseline ruling), base e79b86f + Part B (unpushed)

Part B = `docs/walkthroughs/2026-11-19-d1-sba-loop-and-layer-recheck.md` §B3 as written: layer-2/4 `LayerEntriesFor` returns
candidates (object on the battlefield; locked set holds it; source on the battlefield), ordered by `DependencyOrder`; `ControllerPass`/
`TypesPass` re-check each against the running controller/types; `AppliedLayerEntries` feeds the 4-argument `EntryAppliesTo` (302.6).
Probe: old algorithm (filter on printed values, order, apply; L4 re-check on running types) vs `AppliedLayerEntries`, per object,
at every log prefix of: the 8 golden logs, the 6 recorded A2 dependency logs, and every suite engine seen by `ValidateState`
(all test classes except the fuzz and the gate itself).

## Per scenario (only scenarios with a change)

| scenario | object-state checks | L2 applied set changed | L4 applied set changed | derived controller changed | derived types changed | derived subtypes changed |
|---|---|---|---|---|---|---|
| A2 recorded dependency log a2-dep0 (A2OrderGateTests) | 5817 | 0 | 3 | 0 | 0 | 3 |
| A2 recorded dependency log a2-dep2 (A2OrderGateTests) | 47066 | 6 | 0 | 0 | 0 | 0 |
| A2 recorded dependency log a2-dep3 (A2OrderGateTests) | 60563 | 2404 | 0 | 0 | 0 | 0 |
| A2 recorded dependency log a2-dep4 (A2OrderGateTests) | 66216 | 2020 | 0 | 0 | 0 | 0 |
| ActivatedB2Tests.Test_B2_Layer2_LockedEntry_DependencyOrder_WithAblation | 1510 | 3 | 0 | 0 | 0 | 0 |

Totals: 571686 checks over 42 scenarios; L2 changed 4433, L4 changed 3.


Golden logs: no change. All layer-2 changes leave the derived controller unchanged (they change which entries count as applied,
which 302.6 reads). All 3 layer-4 changes change derived subtypes.

## Worked examples with the CR reading

CR (pin 2026-11-06): 613.8a: an effect depends on another if applying the other "would change ... what it applies to, or what it
does"; 613.8b: a dependent effect waits until just after those effects; effects in a dependency loop apply in timestamp order;
613.8c: after each effect is applied, the order of the remaining effects is reevaluated.

**dep2 @3589, grizzly #155 (stored P1).** #2 ga_ce (each creature -> opponent of P1 = P0) ts 3588; #1 ga_cy (creatures P0 controls
-> P0) ts 2267. #1 depends on #2 (applying #2 puts the grizzly into #1's set, 613.8a); #2 does not depend on #1 (#1 alone changes
nothing). Order #2, #1 (613.8b). #2: P1 -> P0. #1: the grizzly is now P0's, so #1 applies (no change of controller). **After is
right:** applied {#2, #1}; old {#2} judged #1 on the printed controller P1. Controller P0 either way.

**dep3 @2479, grizzly #152 (stored P1).** Same shape: #1 ga_ce first, then #2 ga_cy applies to the now-P0 grizzly. After is right
(613.8a/b). Controller P0 either way.

**dep3 @3676, grizzly #152.** #1 ga_ce (-> P0), #2 ga_cy (P0's creatures -> P0), #3 ga_co (other creatures P1 controls -> P0).
True dependencies: #2 depends on #1 and on #3 (each would move the grizzly into #2's set); #3 depends on #1 (#1 takes the grizzly
out of #3's set); #3 does not depend on #2 (#2 changes no controller). No loop; order #1, #3, #2. #1: P0. #3: the grizzly is not
P1's: does not apply. #2: applies. **Applied {#1, #2} = new; old {#1, #3} is wrong** (it applied #3 to an object it no longer
applies to). The engine reaches the right set by a different route: its structural keys make #2 and #3 depend on each other (both
read and write controller), a loop, and `DependencyOrder` then falls back to timestamp order for the whole set (#1, #2, #3), which
happens to give the same applied set here. Controller P0 either way.

**dep4 @2970, grizzly #171 (stored P0).** #1 ga_co (other creatures P0 controls -> P1) ts 2830; #2 ga_cy (creatures P1 controls
-> P1) ts 2969. #2 depends on #1 (613.8a); #1 does not depend on #2. #1: P0 -> P1; #2 then applies. After is right; controller P1
either way.

**B2 locked entry (ActivatedB2Tests @1016), grizzly #108 (stored P0).** #2 zorvax_thief (resolution, locked set, -> P1) ts 1016;
#1 zb_co static (other creatures P0 controls -> P1) ts 913. #1 depends on #2 (it takes the grizzly out of #1's set); #2's locked
set (611.2c) depends on nothing. #2: P0 -> P1; #1: the grizzly is not P0's: does not apply. **After {#2} is right; old {#2, #1}
applied #1 against the printed controller** (the B2 finding). Controller P1 either way.

## The 3 layer-4 cases: Part B is WRONG here

dep0 @2210, @2211, @2212 are the same configuration on consecutive prefixes (no layer-relevant event between them). Object #160 is
ga_osub itself (stored P0, printed [Creature]). #1 ga_sub (creatures P0 controls get subtype Forest) ts 1972; #2 ga_rm (each
creature loses the type Creature) ts 2095; #3 ga_osub (OTHER creatures P0 controls gain the type Creature) ts 2209, source = #160.

- True 613.8a: #1 depends on #2 (#2 takes #160 out of #1's set). #3 depends on #2 (#2 removes every creature from #3's set).
  #2 does not depend on #3 (#3 applied alone changes nothing: it adds Creature to objects that are already creatures). No loop.
  Order: #2, then #1 and #3 in timestamp order (613.8b). #2: #160 is no longer a creature. #1: does not apply. #3: never applies
  to its own source. **Correct applied set {#2}; types [], subtypes printed (no Forest). The old engine got this right.**
- Part B: #3 is a candidate for #160 (candidacy does not look at `other`). Structural keys: #2 reads/writes types, #3 reads/writes
  types, so each "depends" on the other: a loop through #3, an entry that can never apply to #160. `DependencyOrder` falls back to
  timestamp order for the WHOLE set (#1, #2, #3), so #1 applies while #160 is still a creature: **applied {#1, #2}, subtypes
  gain Forest. Wrong.** This is the walkthrough's B4 caveat (an inert candidate as the only link of a loop), which it said would not
  arise in these scenarios.
- Two engine approximations combine: (i) candidacy ignores the selector's `self`/`other` constraint, which does not depend on the
  running characteristics; (ii) on a loop, `DependencyOrder` timestamp-orders the whole set, while 613.8b timestamp-orders only the
  loop members.

## Options for the ruling (Part B is not ready as written)
1. **Candidacy honours `self`/`other`** (they never depend on running values). Fixes all 3 cases (#3 drops out, no loop: #2, #1;
   #1 no longer applies). Smallest change; residual: structural keys still over-approximate dependency.
2. 1 + **613.8b exact:** timestamp-order only the members of a loop; keep dependency order for the rest.
3. 1 + **613.8c re-evaluation:** after each applied entry, recompute the order of the remaining ones over the entries that can still
   apply (the fixpoint the walkthrough's Q3 offered and the reviewer declined). Closest to the CR; most code.

## Proposed gate shape (re-baseline with Part B in one ruling)
Keep the trace inputs (8 golden logs, LayerTests/CopyTests engines, the 6 recorded dependency logs) and layers 5/6/7 as they are
(`LayerEntriesFor`, unchanged). For layers 2 and 4, hash `AppliedLayerEntries(obj, layer)`: the entries the derivation actually
applied, in application order, instead of the candidate list. Counters: Lists / Multi24 / Reordered over those applied lists.
Re-record the digest once on the approved Part B commit, with a committed diff (scenario, prefix, object, layer, old -> new
applied list) of every line that moved, which must equal the "after" sets above (and the corrected layer-4 result under the
chosen option).

## Per-test outcomes: head e79b86f vs head + Part B (gate 1, every test)

Only one test changes: `A2OrderGateTests.Test_A2_LayerEntriesFor_OrderUnchanged` (PASS -> FAIL: "expected <238> actual <2971>
lists ordered by dependency"). Full list:

| test | head e79b86f | + Part B |
|---|---|---|
| A2OrderGateTests.Test_A2_LayerEntriesFor_OrderUnchanged | PASS | FAIL |
| A2SelectorTests.Test_A2_LayerOpKey_ReadsFromSelectorFields | PASS | PASS |
| A2SelectorTests.Test_A2_StaticSelectors_MatchExactlyLikeTeamMatches | PASS | PASS |
| A2SelectorTests.Test_A2_TargetSelectors_Semantics | PASS | PASS |
| ActivatedAbilityTests.Test_B1_CounterTargetSpell_CannotTargetAnAbility_B35 | PASS | PASS |
| ActivatedAbilityTests.Test_B1_Counters_RemoveCost_AddEffect_Players | PASS | PASS |
| ActivatedAbilityTests.Test_B1_DiscardCost_ListsOwnHand_B13 | PASS | PASS |
| ActivatedAbilityTests.Test_B1_EveryDecisionType_IsJsonRegistered_WithDecoy | PASS | PASS |
| ActivatedAbilityTests.Test_B1_HandZoneAbility_DiscardThisCard | PASS | PASS |
| ActivatedAbilityTests.Test_B1_IllegalActivation_ChangesNothing_B01_B04_B07_B15 | PASS | PASS |
| ActivatedAbilityTests.Test_B1_ManaChoice_OnlyWhenAmbiguous | PASS | PASS |
| ActivatedAbilityTests.Test_B1_NewRequests_ListAllLegalOptions_AndOnlyVisibleInfo | PASS | PASS |
| ActivatedAbilityTests.Test_B1_OncePerTurn_PerObject_ResetsByTurn_B21_B23_B24 | PASS | PASS |
| ActivatedAbilityTests.Test_B1_OnlyTheController_MayActivate | PASS | PASS |
| ActivatedAbilityTests.Test_B1_Order_ItemBeforeCosts_TriggerAbove_B02_B09 | PASS | PASS |
| ActivatedAbilityTests.Test_B1_PauseInActivation_PayLifeThenSacrifice_BothOrders | PASS | PASS |
| ActivatedAbilityTests.Test_B1_PauseInActivation_UnpayableAtResume_Throws | PASS | PASS |
| ActivatedAbilityTests.Test_B1_PayAllLife_LosesBeforeResolution_B14 | PASS | PASS |
| ActivatedAbilityTests.Test_B1_SacrificedSource_ResolvesFromLki_Lifelink_B11 | PASS | PASS |
| ActivatedAbilityTests.Test_B1_SorceryTiming_B17_B18_B19 | PASS | PASS |
| ActivatedAbilityTests.Test_B1_SummoningSickness_OpponentsTurn_And_Q_B05_B08 | PASS | PASS |
| ActivatedAbilityTests.Test_B1_TargetKilledInResponse_Fizzles_B33_And_RespondsToAbility_B20 | PASS | PASS |
| ActivatedAbilityTests.Test_B1_TargetSacrificedAsCost_Fizzles_B03 | PASS | PASS |
| ActivatedB2FixTests.Test_B2Fix_Humility_RemovesGenericActivatedAbility_613_1f | PASS | PASS |
| ActivatedB2Tests.Test_B2_EffectList_TargetedPumpThenGain_ExpiresAtCleanup | PASS | PASS |
| ActivatedB2Tests.Test_B2_GainControl_302_6_SickUntilNewControllersTurn | PASS | PASS |
| ActivatedB2Tests.Test_B2_GainControl_PersistsAfterSource_LaterTimestampWins_OncePerTurnKept | PASS | PASS |
| ActivatedB2Tests.Test_B2_GrantKeyword_TargetGainsFlying_UntilEndOfTurn | PASS | PASS |
| ActivatedB2Tests.Test_B2_Layer2_LockedEntry_DependencyOrder_WithAblation | PASS | PASS |
| ActivatedB2Tests.Test_B2_LibraryAndTargetedAddMana_GoOnTheStack | PASS | PASS |
| ActivatedB2Tests.Test_B2_Load_ManaAbilityDerivation_605_1a_AndV07Gate | PASS | PASS |
| ActivatedB2Tests.Test_B2_LockedSet_611_2c_LaterCreatureUnaffected_WithAblation | PASS | PASS |
| ActivatedB2Tests.Test_B2_ManaAbility_NoStack_NoPriorityPass_And_Sick | PASS | PASS |
| ActivatedB2Tests.Test_B2_ManaAbility_SacrificePause_BothOrders | PASS | PASS |
| ActivatedB2Tests.Test_B2_Painland_And_TwoColorLand | PASS | PASS |
| CombatScenarioTests.Test_CombatEdge_BlockedStaysBlockedAfterBlockerDies | PASS | PASS |
| CombatScenarioTests.Test_CombatEdge_TriggerSurvivesSourceLeaving | PASS | PASS |
| CombatScenarioTests.Test_CombatScenario_1_FirstStrikeVsRegular | PASS | PASS |
| CombatScenarioTests.Test_CombatScenario_2_TramplePlusDeathtouch | PASS | PASS |
| CombatScenarioTests.Test_CombatScenario_3_DoubleStrikePlusLifelink | PASS | PASS |
| CombatScenarioTests.Test_CombatScenario_4_MultiBlockOrderedTrample | PASS | PASS |
| CombatScenarioTests.Test_CombatScenario_5_FourPlayerSplitWithMidCombatExit | PASS | PASS |
| CombatScenarioTests.Test_CombatScenario_6_SimultaneousDeathsAPNAP | PASS | PASS |
| CombatScenarioTests.Test_CombatScenario_7_CombatDeathMatchesMurderShape | PASS | PASS |
| CombatScenarioTests.Test_CombatScenario_8_RemovedFromCombatDealsNothing | PASS | PASS |
| CombatScenarioTests.Test_CombatScenario_9_FirstStrikeDoubleBlockedDiesTrigger | PASS | PASS |
| CombatShieldTests.Test_CombatShield_BindsScope | PASS | PASS |
| CombatShieldTests.Test_CombatShield_BothOrdersCoverSameCombatEvent | PASS | PASS |
| CombatShieldTests.Test_CombatShield_CandidatesForArm | PASS | PASS |
| CombatShieldTests.Test_CombatShield_CheckCardPass | PASS | PASS |
| CombatShieldTests.Test_CombatShield_CombatOnlyIgnoresNonCombat | PASS | PASS |
| CombatShieldTests.Test_CombatShield_DescribeGolden | PASS | PASS |
| CombatShieldTests.Test_CombatShield_ExhaustionLeavesGeneral | PASS | PASS |
| CombatShieldTests.Test_CombatShield_GeneralStillCoversBoth | PASS | PASS |
| CombatShieldTests.Test_CombatShield_ManifestFlip | PASS | PASS |
| CombatShieldTests.Test_CombatShield_RejectsBadPairings | PASS | PASS |
| CombatShieldTests.Test_CombatShield_SchemaDiffV03V04 | PASS | PASS |
| CombatShieldTests.Test_CombatShield_TangleSpell | PASS | PASS |
| ContractFixTests.Test_F3_SchemaInvalidCardKeysAndLayoutCase_Rejected | PASS | PASS |
| ContractFixTests.Test_F4_SelfExcludes_OnlyReachableConstraints | PASS | PASS |
| ContractFixTests.Test_F5_EscapedKeysAndValues_SameVerdict | PASS | PASS |
| CopyActivatedTests.Test_D1Copy_CloneOfDork_OffersCopiedManaAbility_SickThenNot | PASS | PASS |
| CopyActivatedTests.Test_D1Copy_CloneOfRitualist_SacrificePause_BothOrders | PASS | PASS |
| CopyActivatedTests.Test_D1Copy_CloneOfTyrant_ResolvesAfterCopyIsGone | PASS | PASS |
| CopyActivatedTests.Test_D1Copy_CopyOfVanilla_OffersNone_AndCopierLosesItsPrinted | PASS | PASS |
| CopyActivatedTests.Test_D1Copy_CopyUnderHumility_HasNoAbility_613_1f_After_613_1a | PASS | PASS |
| CopyActivatedTests.Test_D1Copy_TokenCopy_HasTheAbility | PASS | PASS |
| CopyTests.Test_Copy_BindAll | PASS | PASS |
| CopyTests.Test_Copy_CheckCardPass | PASS | PASS |
| CopyTests.Test_Copy_ChooseAndTokenBind | PASS | PASS |
| CopyTests.Test_Copy_ChooseNewTargetsRejectsIllegal | PASS | PASS |
| CopyTests.Test_Copy_ChooseNewTargetsRetargets | PASS | PASS |
| CopyTests.Test_Copy_ChooseNoLegalOptionsKeepsSame | PASS | PASS |
| CopyTests.Test_Copy_ChooseTargetlessCopiesWithoutPause | PASS | PASS |
| CopyTests.Test_Copy_CloneCopiesETBTrigger | PASS | PASS |
| CopyTests.Test_Copy_CloneEntersAsCopy | PASS | PASS |
| CopyTests.Test_Copy_CloneExceptionsAndCounters | PASS | PASS |
| CopyTests.Test_Copy_CloneFizzlesWhenTargetGone | PASS | PASS |
| CopyTests.Test_Copy_CloneOfPumpedIgnoresPumpButKeepsLayers | PASS | PASS |
| CopyTests.Test_Copy_CopyChainUnionsExceptions | PASS | PASS |
| CopyTests.Test_Copy_CopyRetiresWhenObjectLeaves | PASS | PASS |
| CopyTests.Test_Copy_CounteredCopyCeasesToExist | PASS | PASS |
| CopyTests.Test_Copy_DescribeGoldens | PASS | PASS |
| CopyTests.Test_Copy_FizzledCopyCeasesToExist | PASS | PASS |
| CopyTests.Test_Copy_LegendRuleSeesCopiedName | PASS | PASS |
| CopyTests.Test_Copy_ManifestFlip | PASS | PASS |
| CopyTests.Test_Copy_RejectDeferredAndBadPairings | PASS | PASS |
| CopyTests.Test_Copy_RejectUnknownNodes | PASS | PASS |
| CopyTests.Test_Copy_SpellCopyCeasesToExist | PASS | PASS |
| CopyTests.Test_Copy_TokenCopiesACopy | PASS | PASS |
| CopyTests.Test_Copy_TokenCreatesCopyOfTarget | PASS | PASS |
| CopyTests.Test_Copy_TokenFizzlesWhenTargetGone | PASS | PASS |
| CopyTests.Test_Copy_TokenRetiresOnDeath | PASS | PASS |
| CopyTests.Test_Copy_TwincastCopiesCreatureSpell | PASS | PASS |
| CopyTests.Test_Copy_TwincastCopiesSpellSameTargets | PASS | PASS |
| CopyTests.Test_Copy_TwincastFizzlesWhenTargetGone | PASS | PASS |
| CrossKindInsteadTests.Test_Combat_PlayerLossPrunesBlockerOrders | PASS | PASS |
| CrossKindInsteadTests.Test_CrossKind_ChainDamageDrawTokenTerminates | PASS | PASS |
| CrossKindInsteadTests.Test_CrossKind_CheckCardPass | PASS | PASS |
| CrossKindInsteadTests.Test_CrossKind_DamageToGainLive | PASS | PASS |
| CrossKindInsteadTests.Test_CrossKind_DamageToTokenLive | PASS | PASS |
| CrossKindInsteadTests.Test_CrossKind_DescribeGoldens | PASS | PASS |
| CrossKindInsteadTests.Test_CrossKind_DrawToTokenLive | PASS | PASS |
| CrossKindInsteadTests.Test_CrossKind_ExclusionThreadedAcrossKinds | PASS | PASS |
| CrossKindInsteadTests.Test_CrossKind_LoaderBinds | PASS | PASS |
| CrossKindInsteadTests.Test_CrossKind_LoaderRejects | PASS | PASS |
| CrossKindInsteadTests.Test_CrossKind_ManifestFlip | PASS | PASS |
| CrossKindInsteadTests.Test_CrossKind_PreventVsEmitBothOrders | PASS | PASS |
| CrossKindInsteadTests.Test_CrossKind_SchemaDiffV04V05 | PASS | PASS |
| CrossKindInsteadTests.Test_Log_SeqGapsAreLegalAndLookupIsBySeq | PASS | PASS |
| CrossKindInsteadTests.Test_MoveZone_LoudWhenInsteadEmissionConsumesTail | PASS | PASS |
| CrossKindInsteadTests.Test_Tail_FastPathInsteadEmissionRunsSpellTailOnce | PASS | PASS |
| CrossKindInsteadTests.Test_Tail_PausedResumeBothOrdersRunsSpellTailOnce | PASS | PASS |
| D1SbaLoopTests.Test_D1Sba_ProgressIsNotARepeat_BlockerDiesThenFixedPoint | PASS | PASS |
| D1SbaLoopTests.Test_D1Sba_ReexecutedEngine_SameContinuation | PASS | PASS |
| D1SbaLoopTests.Test_D1Sba_SkipDies_LethalDamage_IsADraw | PASS | PASS |
| D1SbaLoopTests.Test_D1Sba_ThreePlayers_DrawEndsTheWholeGame | PASS | PASS |
| D1SbaLoopTests.Test_D1Sba_TwoDiesReplacements_BothOrders | PASS | PASS |
| DslTests.Test_Dsl_Capabilities_ListsImplementedNodes | PASS | PASS |
| DslTests.Test_Dsl_CastUnsupported_RejectedWithReason | PASS | PASS |
| DslTests.Test_Dsl_CheckCard_Pass | PASS | PASS |
| DslTests.Test_Dsl_CheckCard_Unsupported | PASS | PASS |
| DslTests.Test_Dsl_MigratedSetFullySupported | PASS | PASS |
| DslTests.Test_Dsl_ModalAndMultiface_Unsupported | PASS | PASS |
| DslTests.Test_Dsl_UnknownEffectNode_Unsupported | PASS | PASS |
| DslTests.Test_Dsl_UnknownKeyword_Unsupported | PASS | PASS |
| DslTests.Test_Dsl_UnknownTrigger_Unsupported | PASS | PASS |
| DslTests.Test_Dsl_VersionRejected | PASS | PASS |
| DslTests.Test_Dsl_WiredEffectNode_Supported | PASS | PASS |
| DurationTests.Test_Duration_AsLongAsCommanderGate | PASS | PASS |
| DurationTests.Test_Duration_AsLongAsControlsGate | PASS | PASS |
| DurationTests.Test_Duration_AsLongAsRequiresWhile | PASS | PASS |
| DurationTests.Test_Duration_AsymmetricPumpUnsupported | PASS | PASS |
| DurationTests.Test_Duration_CheckCardPass | PASS | PASS |
| DurationTests.Test_Duration_DescribeGoldens | PASS | PASS |
| DurationTests.Test_Duration_IndefiniteRetiresWhenSourceLeaves | PASS | PASS |
| DurationTests.Test_Duration_IndefiniteSurvivesTurn | PASS | PASS |
| DurationTests.Test_Duration_LayerNodesBindNow | PASS | PASS |
| DurationTests.Test_Duration_ManifestLists | PASS | PASS |
| DurationTests.Test_Duration_StaticDurationsBind | PASS | PASS |
| DurationTests.Test_Duration_UntilEndOfTurnExpiresInCleanup | PASS | PASS |
| DurationTests.Test_Duration_UpkeepDelayBinds | PASS | PASS |
| DurationTests.Test_Duration_UpkeepDelayFiresAtUpkeep | PASS | PASS |
| DurationTests.Test_Duration_WhileOnlyWithAsLongAs | PASS | PASS |
| DurationTests.Test_Duration_WhileShapes | PASS | PASS |
| DurationTests.Test_Duration_WhileSourceRemainsRetires | PASS | PASS |
| EdgeCaseTests.Test_Edge_104_704_DrawEmpty_ThenLosesAtSBA | PASS | PASS |
| EdgeCaseTests.Test_Edge_106_ManaEmpties_BetweenSteps | PASS | PASS |
| EdgeCaseTests.Test_Edge_400_ObjectIdentity_AfterZoneMoves | PASS | PASS |
| EdgeCaseTests.Test_Edge_601_608_Counterspell_RespondsToSpell | PASS | PASS |
| EdgeCaseTests.Test_Edge_603_APNAP_SimultaneousTriggers | PASS | PASS |
| EdgeCaseTests.Test_Edge_608_Fizzle_IllegalTargets | PASS | PASS |
| EdgeCaseTests.Test_Edge_800_LeaveMidTurn_ActivePlayer | PASS | PASS |
| EdgeCaseTests.Test_Edge_800_LeaveMidTurn_HoldingPriority | PASS | PASS |
| EdgeCaseTests.Test_Edge_Determinism_SameSeed_SameGame | PASS | PASS |
| EdgeCaseTests.Test_Edge_Rejections_NeverCrash_IllegalActions | PASS | PASS |
| EntersTappedTests.Test_EntersTapped_CloneOfEntersTappedPermanent | PASS | PASS |
| EntersTappedTests.Test_EntersTapped_ControlCastEntersTapped | PASS | PASS |
| EntersTappedTests.Test_EntersTapped_CopyBranchKeepsCallerFlag | PASS | PASS |
| EntersTappedTests.Test_EntersTapped_CopyTokenOfEntersTappedCreature | PASS | PASS |
| EntersTappedTests.Test_EntersTapped_EffectMoveZoneToBattlefield | PASS | PASS |
| EntersTappedTests.Test_EntersTapped_RedirectToBattlefield | PASS | PASS |
| ExamplesV06Tests.Test_Contract_ExamplesV06_AreTheEnginesLowering | PASS | PASS |
| Fixes031Tests.Test_Fix031_LeaverOwnedSpell_LeavesTheStack | PASS | PASS |
| Fixes031Tests.Test_Fix031_TargetedLoseLifeSpell_IsCastable | PASS | PASS |
| FuzzTests.Test_Fuzz_1000SeededRandomGames_CompleteWithoutIllegalState | PASS | PASS |
| FuzzTests.Test_Fuzz_RegressionSeeds_ExamplePool | PASS | PASS |
| HardeningTests.Test_Capabilities_CardTypesAndSupertypesAreLoaderTables | PASS | PASS |
| HardeningTests.Test_Capabilities_EffectNodesRoundTrip | PASS | PASS |
| HardeningTests.Test_Capabilities_InsteadPairingsRoundTrip | PASS | PASS |
| HardeningTests.Test_Capabilities_KeywordCostConditionRoundTrip | PASS | PASS |
| HardeningTests.Test_Capabilities_LayoutsRoundTrip | PASS | PASS |
| HardeningTests.Test_Capabilities_LimitTablesAreLoaderTables | PASS | PASS |
| HardeningTests.Test_Capabilities_ManifestMatchesDispatchTables | PASS | PASS |
| HardeningTests.Test_Capabilities_ManifestShape | PASS | PASS |
| HardeningTests.Test_Capabilities_SpellTriplesGrid | PASS | PASS |
| HardeningTests.Test_Capabilities_TriggerEventsRoundTrip | PASS | PASS |
| HardeningTests.Test_CheckCard_ExpectSpellDraws | PASS | PASS |
| HardeningTests.Test_CheckCard_ExpectTargetDestroyed | PASS | PASS |
| HardeningTests.Test_CheckCard_ExpectTriggerDrawsAndLife | PASS | PASS |
| HardeningTests.Test_CheckCard_ExpectUnknownKeyFails | PASS | PASS |
| HardeningTests.Test_Describe_AllCardsDeterministic | PASS | PASS |
| HardeningTests.Test_Describe_CliShape | PASS | PASS |
| HardeningTests.Test_Describe_Goldens | PASS | PASS |
| HardeningTests.Test_Describe_UnsupportedRendersReason | PASS | PASS |
| HardeningTests.Test_DslVersion_AcceptRejectMatrix | PASS | PASS |
| HardeningTests.Test_DslVersion_EveryAcceptedVersionHasASchemaFile | PASS | PASS |
| HardeningTests.Test_Dsl_NonStringEnumFieldsNeverLoadSilently | PASS | PASS |
| HardeningTests.Test_SchemaDiff_AdditionNeedsMinor | PASS | PASS |
| HardeningTests.Test_SchemaDiff_AppendedOneOfBranchIsAdditive | PASS | PASS |
| HardeningTests.Test_SchemaDiff_CombinatorChanges | PASS | PASS |
| HardeningTests.Test_SchemaDiff_Identical | PASS | PASS |
| HardeningTests.Test_SchemaDiff_PropertiesAreSeen_R3 | PASS | PASS |
| HardeningTests.Test_SchemaDiff_RemovalNeedsMajor | PASS | PASS |
| HardeningTests.Test_SchemaDiff_RequiredAndPatternAreBreaking | PASS | PASS |
| HardeningTests.Test_SchemaDiff_VersionMarkerPatternExempt | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_DoublingBinds | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_DoublingCheckCardPass | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_DoublingDescribeGolden | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_DoublingSingle | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_DoublingTwoDoublers | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_DoublingVsFlatOrders | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_DrawTriggersPerCard_GainTriggersNone | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_FaithmenderDoubleReenters | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_FaithmenderSingleFlat | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_LoaderPairings | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_ManifestFlip | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_ReflectionVsHushBothOrders | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_SelfChainTerminates | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_SpellDrawFansOut | PASS | PASS |
| InsteadDrawGainTests.Test_Instead_TwoReflectionsCompoundToFour | PASS | PASS |
| InvariantTests.Test_Inv01_EngineHasNoNetworkClockLlmDependencies | PASS | PASS |
| InvariantTests.Test_Inv02_StateImmutable_ReplayMatches100Games | PASS | PASS |
| InvariantTests.Test_Inv02_StateTypesHoldNoMutableCollection | PASS | PASS |
| InvariantTests.Test_Inv03_EventsCarrySeqCauseIds_ApplierGeneratesNothing | PASS | PASS |
| InvariantTests.Test_Inv04_LogAloneRebuildsState_NoRulesLogic | PASS | PASS |
| InvariantTests.Test_Inv05_ZoneChangeIsOneEventShape | PASS | PASS |
| InvariantTests.Test_Inv06_PreEventHookCoversDrawDamageLifeZone | PASS | PASS |
| InvariantTests.Test_Inv07_PendingTriggersInState_CreationLogged | PASS | PASS |
| InvariantTests.Test_Inv08_DecisionsAndShufflesLogged | PASS | PASS |
| InvariantTests.Test_Inv09_CardsAreData_UnsupportedNamesReason | PASS | PASS |
| InvariantTests.Test_Inv10_DerivedCharacteristicsComputedNeverCached | PASS | PASS |
| InvariantTests.Test_Inv11_DependencyOrderIsTheOnlyLayer24Ordering | PASS | PASS |
| InvariantTests.Test_Inv11_RuleLogicLivesInItsDesignatedModule | PASS | PASS |
| InvariantTests.Test_Inv11_SbaFixedPointLivesNextToRunSbaOnce | PASS | PASS |
| InvariantTests.Test_Inv12_ManifestEqualsDispatchTables | PASS | PASS |
| InvariantTests.Test_Inv13_SchemaBumpFollowsVersionOkGate | PASS | PASS |
| InvariantTests.Test_Inv14_FormatDataExternal_LoaderAndEmptyBans | PASS | PASS |
| InvariantTests.Test_Inv15_IllegalActionsReturnRejectionsNeverThrow | PASS | PASS |
| InvariantTests.Test_Inv16_LogPositionAlwaysMatchesSeqOrder | PASS | PASS |
| InvariantTests.Test_Inv17_SpellCopyCeasesToExist_NeverZoneMoves | PASS | PASS |
| InvariantTests.Test_Inv18_PausedOutcomeComputedFreshAtResume | PASS | PASS |
| InvariantTests.Test_Inv19_TokenCreationIsAReplacementSink | PASS | PASS |
| InvariantTests.Test_Inv21_SelectorsReadOnlyTheCharacteristicsView | PASS | PASS |
| LayerTests.Test_Layer_AllNineNodesBind | PASS | PASS |
| LayerTests.Test_Layer_AsLongAsGate | PASS | PASS |
| LayerTests.Test_Layer_AsLongAsPairingForNewNodes | PASS | PASS |
| LayerTests.Test_Layer_ChangeTypesColors | PASS | PASS |
| LayerTests.Test_Layer_CheckCardPass | PASS | PASS |
| LayerTests.Test_Layer_DefineAndCounters | PASS | PASS |
| LayerTests.Test_Layer_DependencyBeatsTimestamp | PASS | PASS |
| LayerTests.Test_Layer_DependencyOrderUnit | PASS | PASS |
| LayerTests.Test_Layer_DescribeGoldens | PASS | PASS |
| LayerTests.Test_Layer_DorkSilenced | PASS | PASS |
| LayerTests.Test_Layer_HumilityAfterRancor | PASS | PASS |
| LayerTests.Test_Layer_ImpSilenced | PASS | PASS |
| LayerTests.Test_Layer_ManifestFlip | PASS | PASS |
| LayerTests.Test_Layer_RancorAfterHumility | PASS | PASS |
| LayerTests.Test_Layer_RuneMareSilenced | PASS | PASS |
| LayerTests.Test_Layer_SetAndModify | PASS | PASS |
| LayerTests.Test_Layer_SetController | PASS | PASS |
| LayerTests.Test_Layer_StrictPairing | PASS | PASS |
| LayerTests.Test_Layer_Targets | PASS | PASS |
| LayerTests.Test_Layer_TiebreakKeepsOwnGrant | PASS | PASS |
| LayerTests.Test_Layer_TiebreakWorkedExample | PASS | PASS |
| LayerTests.Test_Layer_UntilEndOfTurnThroughLayers | PASS | PASS |
| LayerTests.Test_Layer_WardGone | PASS | PASS |
| MigrationTests.Test_Migration_CardsJsonReloadIdentical | PASS | PASS |
| MigrationTests.Test_Migration_PumpAsymmetricStillRejected | PASS | PASS |
| MigrationTests.Test_Migration_PumpNormalizesToModifyPT | PASS | PASS |
| NodeWiringTests.Test_Wire_BoltBinding | PASS | PASS |
| NodeWiringTests.Test_Wire_BoltKillsBear | PASS | PASS |
| NodeWiringTests.Test_Wire_CheckCard_LifeLostExpect | PASS | PASS |
| NodeWiringTests.Test_Wire_CheckCard_Pass | PASS | PASS |
| NodeWiringTests.Test_Wire_CounterAndZoneBindings | PASS | PASS |
| NodeWiringTests.Test_Wire_CountersPump | PASS | PASS |
| NodeWiringTests.Test_Wire_DescribeGoldens | PASS | PASS |
| NodeWiringTests.Test_Wire_FixedBindings | PASS | PASS |
| NodeWiringTests.Test_Wire_LoseLifeIsNotDamage | PASS | PASS |
| NodeWiringTests.Test_Wire_TokenBinding | PASS | PASS |
| NodeWiringTests.Test_Wire_TokensEnter | PASS | PASS |
| NodeWiringTests.Test_Wire_TriggerBindings | PASS | PASS |
| NodeWiringTests.Test_Wire_TriggerBurn | PASS | PASS |
| NodeWiringTests.Test_Wire_TriggerLeech | PASS | PASS |
| NodeWiringTests.Test_Wire_TuckTop | PASS | PASS |
| NodeWiringTests.Test_Wire_UnsummonReturns | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_FileAndPoolParity | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T01_Self_does_not_trigger_another | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T02_Opponent_watcher_only_counts_opponents | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T03_Nontoken_excludes_tokens | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T04_Goblin_check_uses_battlefield_with_continuous_effect | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T05_Two_entering_Watchers_see_each_other | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T06_Stationary_watcher_sees_two_simultaneous_entrants | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T07_Token_pair_triggers_twice | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T08_Two_Goblins_entering_together_trigger_twice | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T09_Dying_source_still_sees_others_dying_with_it | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T10_Look_back_checks_who_controlled_just_before | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T11_Exiled_instead_never_dies | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T12_Animated_land_dying_counts_as_creature_dying | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T13_Steal_after_trigger_does_not_steal_ability | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T14_Source_removed_before_resolution_still_resolves | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T15_Steal_before_event_gives_trigger_to_new_controller | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T16_Stolen_death_watcher_triggers_for_thief | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T17_Two_of_your_triggers_you_order | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T18_APNAP_active_first_on_stack_resolves_last | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T19_Four_player_APNAP_order | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T20_Order_changes_whether_token_gets_buff | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T21_Triggers_wait_for_spell_to_finish | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T22_Deaths_to_state_actions_trigger_after_check | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T23_Combat_deaths_wait_for_state_actions | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T24_Spell_causing_death_and_entry_waits_together | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T25_Intervening_if_false_at_event_never_triggers | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T26_True_at_trigger_false_on_resolution_does_nothing | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T27_True_both_times_resolves | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T28_Separate_events_checked_separately | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T29_One_or_more_dies_once_for_simultaneous | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T30_A_creature_dies_once_per_creature | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T31_Counting_how_many_entered | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T32_Same_one_or_more_in_separate_events_triggers_twice | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T33_No_legal_target_removed_without_resolving | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T34_You_may_chosen_on_resolution | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T35_Multi_target_partial_still_resolves | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T36_Single_illegal_target_fizzles | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T37_Entering_source_still_sees_simultaneous_others | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T38_Face_down_Goblin_has_no_subtype | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T39_Enter_then_leave_still_resolves | PASS | PASS |
| PerchanceTriggerTests.Test_Perchance_T40_Copy_enters_as_what_it_copies | PASS | PASS |
| Phase1RevisionTests.Test_Phase1_DeathShapeUnified_SpellAndSBA | PASS | PASS |
| Phase1RevisionTests.Test_Phase1_PreEventHook_IsIdentityInPhase2 | PASS | PASS |
| Phase1RevisionTests.Test_Phase1_Scenario9_FullOrderedEventList | PASS | PASS |
| RandomOracleCrossCheck.Test_Contract_RandomOracle2000_LoaderVsCompiler | PASS | PASS |
| ReplacementOrderTests.Test_ReplacementOrder_ExileFirstOnDies | PASS | PASS |
| ReplacementOrderTests.Test_ReplacementOrder_ManifestFlip | PASS | PASS |
| ReplacementOrderTests.Test_ReplacementOrder_ReversedPickTwoShields | PASS | PASS |
| ReplacementOrderTests.Test_ReplacementOrder_SkipFirstOnDies | PASS | PASS |
| ReplacementOrderTests.Test_ReplacementOrder_ValidationRejects | PASS | PASS |
| ReplacementTests.Test_Replacement_BindAll | PASS | PASS |
| ReplacementTests.Test_Replacement_CheckCardPass | PASS | PASS |
| ReplacementTests.Test_Replacement_DescribeGoldens | PASS | PASS |
| ReplacementTests.Test_Replacement_Durations | PASS | PASS |
| ReplacementTests.Test_Replacement_FogPartialExhaust | PASS | PASS |
| ReplacementTests.Test_Replacement_ManifestFlip | PASS | PASS |
| ReplacementTests.Test_Replacement_OrderingTwoShields | PASS | PASS |
| ReplacementTests.Test_Replacement_RejectBadPairingsParams | PASS | PASS |
| ReplacementTests.Test_Replacement_RejectDeferredInsteadAndChosenTargets | PASS | PASS |
| ReplacementTests.Test_Replacement_RejectUnknownsWhileRules | PASS | PASS |
| ReplacementTests.Test_Replacement_RestInPeaceSuppressesDiesTrigger | PASS | PASS |
| ReplacementTests.Test_Replacement_SelfDiesExile | PASS | PASS |
| ReplacementTests.Test_Replacement_SelfScopeFogBank | PASS | PASS |
| ReplacementTests.Test_Replacement_SkipDrawScopeYou | PASS | PASS |
| ReplacementTests.Test_Replacement_SkipLifeLossAndGain | PASS | PASS |
| ReplacementTests.Test_Replacement_StateAtAcrossShieldExhaustion | PASS | PASS |
| ReplacementTests.Test_Replacement_WrathExileInstead | PASS | PASS |
| ReplayTests.Test_Replay_AfterCastsAndCombatStubs_Equal | PASS | PASS |
| ReplayTests.Test_Replay_EventsOnly_NoCardsDatabaseNeeded | PASS | PASS |
| ReplayTests.Test_Replay_LegacyCompatFields_Ignored | PASS | PASS |
| ReplayTests.Test_Replay_Pre029PumpEntriesFold | PASS | PASS |
| ReplayTests.Test_Replay_SchemaV1Log_Rejected | PASS | PASS |
| ReplayTests.Test_Replay_SerializeLog_Rebuild_EqualAfterMulligan | PASS | PASS |
| ReplayTests.Test_Replay_Snapshot_RoundTrip_Equal | PASS | PASS |
| RuleTests_Keywords.Test_302_6_Haste_CanAttackSameTurn | PASS | PASS |
| RuleTests_Keywords.Test_302_6_SummoningSickness_CannotAttack | PASS | PASS |
| RuleTests_Keywords.Test_508_1_CannotAttackItself_Rejected | PASS | PASS |
| RuleTests_Keywords.Test_508_1_DefenderCannotAttack | PASS | PASS |
| RuleTests_Keywords.Test_611_Anthem_PumpsTeam | PASS | PASS |
| RuleTests_Keywords.Test_702_111_Menace_NeedsTwoBlockers | PASS | PASS |
| RuleTests_Keywords.Test_702_11_Hexproof_CannotBeTargetedByOpponents | PASS | PASS |
| RuleTests_Keywords.Test_702_12_Indestructible_SurvivesDestroy | PASS | PASS |
| RuleTests_Keywords.Test_702_15_Lifelink_GainsLife | PASS | PASS |
| RuleTests_Keywords.Test_702_18_Trample_CarriesOverLethal | PASS | PASS |
| RuleTests_Keywords.Test_702_20_Vigilance_DoesNotTap | PASS | PASS |
| RuleTests_Keywords.Test_702_21_Ward_AddedCostAndPayment | PASS | PASS |
| RuleTests_Keywords.Test_702_2_Deathtouch_DestroysToughCreature | PASS | PASS |
| RuleTests_Keywords.Test_702_4_DoubleStrike_DealsTwice | PASS | PASS |
| RuleTests_Keywords.Test_702_7_FirstStrike_KillsBeforeRegular | PASS | PASS |
| RuleTests_Keywords.Test_702_8_Flash_CastOffTurn | PASS | PASS |
| RuleTests_Keywords.Test_702_9_Flying_EvasionAndReach | PASS | PASS |
| RuleTests_Keywords.Test_702_9_Flying_UnblockableDealsDamage | PASS | PASS |
| RuleTests_Keywords.Test_800_PoisonCounters_StubbedModel | PASS | PASS |
| RuleTests_Mana.Test_106_4_ManaEmpties_OnStepChange | PASS | PASS |
| RuleTests_Mana.Test_106_ManaPayment_GenericFrom_Explicit | PASS | PASS |
| RuleTests_Mana.Test_202_ManaCost_ParseAndCanPay | PASS | PASS |
| RuleTests_Mana.Test_202_ManaPayment_InsufficientMana_Rejected | PASS | PASS |
| RuleTests_Mana.Test_605_1b_ManaAbility_TapAddsMana | PASS | PASS |
| RuleTests_Mulligan.Test_103_4_London_KeepSeven_NoBottom | PASS | PASS |
| RuleTests_Mulligan.Test_103_4_London_MulliganOnce_DrawSevenThenBottomOne | PASS | PASS |
| RuleTests_Mulligan.Test_103_4_London_MulliganTwice_BottomTwo | PASS | PASS |
| RuleTests_Mulligan.Test_103_4_Mulligan_Rejection_WrongCount | PASS | PASS |
| RuleTests_Players.Test_104_TurnOrder_SixPlayers_Cycles | PASS | PASS |
| RuleTests_Players.Test_104_TurnOrder_TwoToSix_AllSupported | PASS | PASS |
| RuleTests_Players.Test_800_4_Leaving_RemovesOwnedObjects | PASS | PASS |
| RuleTests_Players.Test_800_Leaving_ActivePlayerMidTurn_NextTurnStarts | PASS | PASS |
| RuleTests_Players.Test_800_Leaving_HoldingPriority_PassesOn | PASS | PASS |
| RuleTests_Players.Test_800_Leaving_StackSpellsRemoved | PASS | PASS |
| RuleTests_PriorityStack.Test_116_Priority_ActivePlayerFirst | PASS | PASS |
| RuleTests_PriorityStack.Test_117_PassPriority_EmptyStackAdvancesStep | PASS | PASS |
| RuleTests_PriorityStack.Test_307_SorcerySpeed_OnlyOwnMainEmptyStack | PASS | PASS |
| RuleTests_PriorityStack.Test_405_Stack_LIFO_LastInFirstOut | PASS | PASS |
| RuleTests_PriorityStack.Test_601_Casting_EmitsTargetsThenMana | PASS | PASS |
| RuleTests_PriorityStack.Test_608_2b_Fizzle_AllTargetsIllegal_NoEffect | PASS | PASS |
| RuleTests_SBA.Test_704_5a_NegativeLife_Loses | PASS | PASS |
| RuleTests_SBA.Test_704_5a_ZeroOrLessLife_LosesImmediately | PASS | PASS |
| RuleTests_SBA.Test_704_5b_DrawFromEmptyLibrary_LosesAtNextSBA | PASS | PASS |
| RuleTests_SBA.Test_704_5f_ZeroToughness_PutIntoGraveyard | PASS | PASS |
| RuleTests_SBA.Test_704_5g_LethalDamage_Destroyed | PASS | PASS |
| RuleTests_SBA.Test_704_5j_LegendRule_OneRemains | PASS | PASS |
| RuleTests_SBA.Test_704_UnifiedDeathShape_SbaAndSpellDestroy | PASS | PASS |
| RuleTests_Triggers.Test_113_AbilityContainers_StaticPlaceholder | PASS | PASS |
| RuleTests_Triggers.Test_603_3b_APNAP_SimultaneousTriggers_OrderedByController | PASS | PASS |
| RuleTests_Triggers.Test_603_4_InterveningIf_LoyalSquire | PASS | PASS |
| RuleTests_Triggers.Test_603_AttacksTrigger_WarHerald | PASS | PASS |
| RuleTests_Triggers.Test_603_DealsDamageTrigger_BloodScribe | PASS | PASS |
| RuleTests_Triggers.Test_603_DelayedTrigger_DuskRogue | PASS | PASS |
| RuleTests_Triggers.Test_603_EndAndDrawTriggers_OmenHeron | PASS | PASS |
| RuleTests_Triggers.Test_603_LeavesTrigger_FleeingScout | PASS | PASS |
| RuleTests_Triggers.Test_603_Triggered_Basic_ETBDrawsCard | PASS | PASS |
| RuleTests_Triggers.Test_603_UpkeepTrigger_DawnPriest | PASS | PASS |
| RuleTests_Turns.Test_115_2a_PlayLand_OnlySorcerySpeedEmptyStack | PASS | PASS |
| RuleTests_Turns.Test_500_4_SkippedStep_SkipsDraw | PASS | PASS |
| RuleTests_Turns.Test_500_7_ExtraTurns_QueuedAndTaken | PASS | PASS |
| RuleTests_Turns.Test_500_TurnOrder_AlternatesTwoPlayers | PASS | PASS |
| RuleTests_Turns.Test_502_3_Untap_NoPriorityGranted | PASS | PASS |
| RuleTests_Turns.Test_504_DrawStep_DrawsExceptFirstTurn | PASS | PASS |
| RuleTests_Turns.Test_514_Cleanup_DiscardDownToSeven | PASS | PASS |
| RuleTests_Zones.Test_400_7_ObjectIdentity_DestroyCreatesNewGraveObject | PASS | PASS |
| RuleTests_Zones.Test_400_7_ZoneChange_NewIdentity_HandToBattlefield | PASS | PASS |
| RuleTests_Zones.Test_400_7_ZoneChange_NewIdentity_LibraryToHand | PASS | PASS |
| RuleTests_Zones.Test_400_7_ZoneChange_NewIdentity_StackToBattlefield | PASS | PASS |
| RuleTests_Zones.Test_400_Zones_AllPresent | PASS | PASS |
| ScenarioTests.Test_Scenario_1_FullTwoPlayerTurnCycle | PASS | PASS |
| ScenarioTests.Test_Scenario_2_CounterspellWar | PASS | PASS |
| ScenarioTests.Test_Scenario_3_Fizzle | PASS | PASS |
| ScenarioTests.Test_Scenario_4_EmptyLibraryLoss | PASS | PASS |
| ScenarioTests.Test_Scenario_5_MulliganSequence | PASS | PASS |
| ScenarioTests.Test_Scenario_6_MireImpDiesDraws | PASS | PASS |
| SchemaV08Tests.Test_SchemaV08_AbilityIsAnyOfOverTheV07Branches_F1 | PASS | PASS |
| SpellShieldTests.Test_SpellShield_CounterCreatesNothing | PASS | PASS |
| SpellShieldTests.Test_SpellShield_FizzleCreatesNothing | PASS | PASS |
| SpellShieldTests.Test_SpellShield_FogLiveUntilEndOfTurn | PASS | PASS |
| SpellShieldTests.Test_SpellShield_LoaderBindsSpellPositionDurations | PASS | PASS |
| SpellShieldTests.Test_SpellShield_LoaderRejectsWhileSourceRemainsAtSpellPosition | PASS | PASS |
| SpellShieldTests.Test_SpellShield_ManifestFlip | PASS | PASS |
| SpellShieldTests.Test_SpellShield_PermanentAnchoredRegression | PASS | PASS |
| SpellShieldTests.Test_SpellShield_ReversedPickOrderingWithSeq | PASS | PASS |
| SpellShieldTests.Test_SpellShield_SelfApplicationOwnMove | PASS | PASS |
| SpellShieldTests.Test_SpellShield_SkipKeepsShield | PASS | PASS |
| SpellShieldTests.Test_SpellShield_TwincastCeaseSurvival | PASS | PASS |
| SubtypeTableTests.Test_Subtypes_ApostropheSpellings_AreOne | PASS | PASS |
| SubtypeTableTests.Test_Subtypes_ProxyDifferences_ResolvedByTheCr | PASS | PASS |
| SubtypeTableTests.Test_Subtypes_TableIsTheCrJson | PASS | PASS |
| V06GridTests.Test_V06_Ablation_AddEffectNodeWithoutSlotSignature_ThrowsAtStartup | PASS | PASS |
| V06GridTests.Test_V06_Ablation_DeleteConstraint_RandomLayerFails | PASS | PASS |
| V06GridTests.Test_V06_Ablation_DropSelectorFieldPosition_FlipsGridCell | PASS | PASS |
| V06GridTests.Test_V06_Ablation_OtherLies_EachCaught | PASS | PASS |
| V06GridTests.Test_V06_Ablation_SchemaFieldWithoutVersionCut_FailsSchemaDiff | PASS | PASS |
| V06GridTests.Test_V06_Ablation_SwapConstraintPredicate_RandomLayerFails | PASS | PASS |
| V06GridTests.Test_V06_AllPairs_LoaderEqualsOracle | PASS | PASS |
| V06GridTests.Test_V06_AmountEvaluator_DispatchesOnEvaluatedAt | PASS | PASS |
| V06GridTests.Test_V06_Baselines_AgreeAndRun | PASS | PASS |
| V06GridTests.Test_V06_Constraints_AreData_OracleNamesNone | PASS | PASS |
| V06GridTests.Test_V06_Grid_PerSlot_LoaderEqualsOracle | PASS | PASS |
| V06GridTests.Test_V06_Grid_SpellTriples_ThroughV06 | PASS | PASS |
| V06GridTests.Test_V06_KeywordExpansions_PassTheSameOracle | PASS | PASS |
| V06GridTests.Test_V06_Random20000_LoaderEqualsOracle | PASS | PASS |
| V06GridTests.Test_V06_Subtypes_EveryEntry_CardSideAndSelectorSide | PASS | PASS |
| V06GridTests.Test_V06_Tables_SelfConsistent_AndManifestIsTheirProjection | PASS | PASS |
| V06GridTests.Test_V06_UnreachablePositions_AreExactlyThoseWithNoHostSlot | PASS | PASS |
| V06LoweringTests.Test_A2_LoweringCrossCheck_CatchesABrokenLowering | PASS | PASS |
| V06LoweringTests.Test_A2_Lowering_EngineAgreesWithTestTranslator | PASS | PASS |
| V06LoweringTests.Test_A2_Lowering_LivePathEqualsPreA2Parse_EveryCard | PASS | PASS |
| V06LoweringTests.Test_V06_Lowering_CheckCardOutcomesMatch_ForEveryExample | PASS | PASS |
| V06LoweringTests.Test_V06_Lowering_EveryExistingCard_LoadsIdentically | PASS | PASS |
| V06ReplayTests.Test_CheckCard_ReportsCauseOnlyForRejectedV06Cards | PASS | PASS |
| V06ReplayTests.Test_Golden_Pre030Logs_ReplayToTheSameState | PASS | PASS |
| VocabularyTests.Test_Vocab_CheckCardPass | PASS | PASS |
| VocabularyTests.Test_Vocab_CommanderBinding | PASS | PASS |
| VocabularyTests.Test_Vocab_CommanderGate | PASS | PASS |
| VocabularyTests.Test_Vocab_DescribeGoldens | PASS | PASS |
| VocabularyTests.Test_Vocab_DestroyAllBinding | PASS | PASS |
| VocabularyTests.Test_Vocab_FireballAnyHitsCreature | PASS | PASS |
| VocabularyTests.Test_Vocab_FireballAnyHitsPlayer | PASS | PASS |
| VocabularyTests.Test_Vocab_ManifestLists | PASS | PASS |
| VocabularyTests.Test_Vocab_OpponentExcludesCaster | PASS | PASS |
| VocabularyTests.Test_Vocab_StrictTargetsAgreement | PASS | PASS |
| VocabularyTests.Test_Vocab_TargetBindings | PASS | PASS |
| VocabularyTests.Test_Vocab_VersionAccept | PASS | PASS |
| VocabularyTests.Test_Vocab_WrathDestroysAll | PASS | PASS |
