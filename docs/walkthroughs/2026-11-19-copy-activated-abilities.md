# Walkthrough — activated abilities of a copy (CR 707.2), for D1's first commit

Ruling 9be8fc7 amendment (Ask 2). Docs only; no code in this slice. Base: engine 0.3.3.

## 1. Where the printed definition is read today
- `EngineActivated.TryAbility` (legality, `WhyCannotActivate`, the commit path): `Cards.TryGet(o.DefinitionId, …)`, then
  `d.Activated[idx]`. Since 0.3.2 (`9be8fc7`) it returns false when a layer-6 `removeAllAbilities` applies (613.1f).
- `EngineActivated.AvailableAbilities` (the priority request's offered actions): the same printed lookup per battlefield
  object.
- The stack item and the mana-ability run record `def.Id` (`StackItem.DefinitionId`, `AbilityRun.DefId`); resolution
  (`ResolveActivated`) looks the definition up again by that id and indexes `Activated[AbilityIndex]`.
- **Mana-ability derivation is not a runtime read.** `ActivatedDef.IsManaAbility` is computed at load (605.1a) per
  definition; whichever definition an object's abilities come from carries its own flag. Nothing to change there.

Effect: a permanent that became a copy (Clone's enter-as-copy, a token copy) offers its *printed* activated abilities and
none of the copied object's (707.2 says the copy has exactly the copiable values, abilities included).

## 2. What it should read
Copiable values are layer 1 (613.1a, 707.2): `EffectHooks.TryEffectiveDef(obj, state, cards)` already returns the copied
definition (the ultimate printed one for a copy chain, with the copy's 707.2 exceptions on keywords/types). Activated
abilities are not touched by those exceptions (the DSL's `except` covers keywords and types only), so the copied
definition's `Activated` list is the copy's list.
Later layers apply on top: layer 6 removal (613.1f) is the existing `AbilitiesRemoved` check, evaluated on the object as
it is (a Humility'd Clone of a creature with `{T}: add {G}` has no abilities). No layer-6 *grant* of an activated ability
exists in the vocabulary, so nothing else applies.

Change (one helper, used by both readers):
```
private bool AbilityDefOf(GameObject o, out CardDefinition d)
    => EffectHooks.TryEffectiveDef(o, State, Cards, out d) && d != null;   // layer 1 (707.2)
```
`TryAbility` and `AvailableAbilities` use it instead of `Cards.TryGet(o.DefinitionId)`. The stack item then records the
*effective* definition's id (`def.Id` is already what is written), so `ResolveActivated` finds the same list by id. The
mana-ability run does the same. No event shape changes, no new state; logs of games without copies are byte-identical.

## 3. LKI when the copy leaves (sacrifice as a cost)
The ability resolves from its definition id on the item, not from the source object, so a sacrificed copy still resolves
the copied ability (113.7a: the ability exists independently of its source). `SourceLki` is taken at activation, before
any cost is paid, by `EffectHooks.LastKnownOf`: power, toughness and legendary-ness are read through the layers
(`TryEffectiveDef`, so a copy's copied values), but `LastKnownInfo.DefinitionId` is the object's **printed** id. No
current effect reads the LKI's definition id (the run reads the controller and, for damage, the source's LKI as a
source), so nothing changes; the walkthrough flags it so a future reader of `Lki.DefinitionId` uses the effective id.
The effective definition id on the item is the only piece resolution needs.

## 4. The A2 order gate
`Test_A2_LayerEntriesFor_OrderUnchanged` folds the engines of `LayerTests` and `CopyTests` scenarios. The change touches
only which activated-ability list an object offers. In `CopyTests` the copied objects are `grizzly`, `anthem_bearer`,
`rune_mare`, `sky_drake`, `t_leg` and the `x_*`/`t_tok*` fixtures; none of them, and none of the copiers, has an
activated ability (in `src/cards.json` only the basic lands have one, and they load as `produces`). So no scenario offers
or takes a different action, every log is byte-identical, and **the digest does not change**. `LayerTests` has no copy.

## 5. Tests to add (each with ValidateState + replay equality)
1. Clone copies a creature with `{T}: add {G}` (`zorvax_dork`): the clone offers the ability as a generic mana ability
   (summoning sickness for the clone, 302.6, next turn it works); the printed Clone has none. Ablation: the printed read.
2. Clone copies a creature with a sacrifice-as-cost mana ability (`zorvax_ritualist`). With `zorvax_rest` and
   `zorvax_hush` in play the sacrifice pauses (616.1): **both orders**, the copy goes where the chosen order sends it, the
   mana is added at resume. The item/run records the copied definition id.
3. Same with a stack ability whose source is sacrificed as its cost (`zorvax_tyrant` copied): resolves after the copy is
   gone, from the copied definition.
4. A copy under Humility (`t_hum`): no activated ability offered or accepted (613.1f after 613.1a).
5. A token copy (`token_copy` shape) of a creature with an activated ability: the token has it.
6. Regression: a copy of a creature *without* activated abilities offers none (and a copier with printed ones loses them).

## 6. Not in scope
Granting activated abilities (no node), copy effects on non-battlefield objects (spell copies have no activated
abilities), the layer 2/4 re-check finding (D1, separate walkthrough).
