// Spells and abilities on the stack (0.3.79, schema v0.48, DECISIONS D116; ruling ENGINE-2026-12-26-stack-copies): "copy target triggered ability you control", "copy that spell or
// ability", "you may choose new targets for it" (707.10, 115.7d-f), and a number added to a die roll (706.2): Strionic Resonator, Wyll's Reversal.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;

namespace MtgEngine;

internal static class StackCopies
{
    internal const string Since = DslVocabulary.Batch16Since, ChangeNode = "chooseNewTargets", RowsToken = "$retargetRows";
    /// <summary>What on the stack is the target: a triggered ability you control; any spell or ability; one with one or more targets (counted as they were chosen, 115.9a).</summary>
    internal const string YourTriggered = "triggeredAbilityYouControl", SpellOrAbility = "targetSpellOrAbility", WithTargets = "targetSpellOrAbilityWithTargets";
    internal const string CopyTriggeredShape = "copyTriggeredAbility", ChangeShape = "chooseNewTargets", RollShape = "rollForNewTargets";
    internal static bool IsWord(string? targetType) => targetType is YourTriggered or SpellOrAbility or WithTargets;

    private const string AnyTarget = "{\"mode\":\"target\",\"of\":\"spellOrAbility\"}", TargetWithTargets = "{\"mode\":\"target\",\"of\":\"spellOrAbility\",\"withTargets\":true}";
    private static string CopyOf(string target) => "{\"node\":\"copySpell\",\"newTargets\":\"choose\",\"target\":" + target + "}";
    private static string Change(string target) => "{\"node\":\"" + ChangeNode + "\",\"target\":" + target + "}";
    private static JsonElement Json(string s) { using var d = JsonDocument.Parse(s); return d.RootElement.Clone(); }
    internal static IEnumerable<AbilityShapes.Shape> Shapes() => new AbilityShapes.Shape[]
    {
        new(CopyTriggeredShape, "activated", Since, Json("[" + CopyOf("{\"controller\":\"you\",\"kind\":\"triggered\",\"mode\":\"target\",\"of\":\"ability\"}") + "]")),
        new(ChangeShape, "spell", Since, Json("[" + Change(AnyTarget) + "]")) { Targets = SpellOrAbility },
        new(RollShape, "spell", Since, Json("[{\"node\":\"rollDice\",\"sides\":\"$die\",\"target\":{\"controller\":\"you\",\"of\":\"player\"},\"plus\":" + GreatestPower + ",\"results\":\"" + RowsToken + "\"}]")) { Targets = WithTargets },
    };
    private const string GreatestPower = "{\"kind\":\"greatest\",\"of\":{\"controller\":\"you\",\"of\":\"permanent\",\"types\":[\"Creature\"]},\"stat\":\"power\"}";
    private static readonly JsonElement ChangeRow = Json("[" + Change(TargetWithTargets) + "]"), ChangeThenCopyRow = Json("[" + Change(TargetWithTargets) + "," + CopyOf(TargetWithTargets) + "]");

    /// <summary>The rows of a roll that a number is added to: in order, without overlap; a row may lie above the die (706.2). The last may have no end.</summary>
    internal static bool Rows(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() == 0) return false;
        int last = 0;
        foreach (var r in v.EnumerateArray())
        {
            if (last == int.MaxValue || r.ValueKind != JsonValueKind.Object || r.EnumerateObject().Any(f => f.Name is not ("min" or "max" or "effects"))) return false;
            if (!r.TryGetProperty("min", out var mn) || mn.ValueKind != JsonValueKind.Number || !mn.TryGetInt32(out int min) || min <= last) return false;
            if (!r.TryGetProperty("effects", out var ef) || !AbilityShapes.Fits(ChangeRow, ef) && !AbilityShapes.Fits(ChangeThenCopyRow, ef)) return false;
            if (!r.TryGetProperty("max", out var mx)) { last = int.MaxValue; continue; }
            if (mx.ValueKind != JsonValueKind.Number || !mx.TryGetInt32(out int max) || max < min || max == int.MaxValue) return false;
            last = max;
        }
        return true;
    }

    internal static ImmutableArray<AbilityEffect>? Lower(string name, JsonElement ef)
    {
        AbilityEffect One(CardEffect e, string word) => new(e, 0, 1, word, null, null, word);
        AbilityEffect Each(JsonElement x, string word) => One(x.GetProperty("node").GetString() == ChangeNode ? CardEffect.ChooseNewTargets : CardEffect.CopyOnStack, word);
        switch (name)
        {
            case CopyTriggeredShape: return ImmutableArray.Create(One(CardEffect.CopyOnStack, YourTriggered));
            case ChangeShape: return ImmutableArray.Create(One(CardEffect.ChooseNewTargets, SpellOrAbility));
            case RollShape:
                var e = ef[0];
                return ImmutableArray.Create(new AbilityEffect(CardEffect.RollDice, 1, 0, "", "you", null, "you", Sides: e.GetProperty("sides").GetInt32(),
                    Results: e.GetProperty("results").EnumerateArray().Select(r => new DiceRow(r.GetProperty("min").GetInt32(), r.TryGetProperty("max", out var mx) ? mx.GetInt32() : null,
                        r.GetProperty("effects").EnumerateArray().Select(x => Each(x, WithTargets)).ToImmutableArray())).ToImmutableArray()) { RollPlus = ComputedAmount.FromJson(e.GetProperty("plus")) });
            default: return null;
        }
    }

    private static string Noun(string word) => word switch
    {
        YourTriggered => "target triggered ability you control", WithTargets => "that spell or ability", _ => "target spell or ability",
    };
    internal static string? Text(AbilityEffect e) => e.Effect switch
    {
        CardEffect.CopyOnStack => $"copy {Noun(e.Word)}. You may choose new targets for the copy",
        CardEffect.ChooseNewTargets => $"you may choose new targets for {Noun(e.Word)}",
        _ => null,
    };

    /// <summary>Which question a staged copy choice is (PendingCopyChoice.Kind).</summary>
    internal enum Ask { SpellCopies = 0, Copy = 1, Change = 2 }

    [Flags] internal enum Ablation { None = 0, KeepsController = 1, CountsAsTrigger = 2, JudgedForChooser = 4, ChangeUnseen = 8, KeptTriggersAgain = 16, AuraCopyIsCreated = 32, NothingAdded = 64 }
    /// <summary>TEST-ONLY ablations (StackCopyTests): the copy keeps the original's controller; it is seen as a trigger put on the stack; an original's new targets are judged for whoever
    /// chooses them; a change of target isn't noticed; an unchanged target is noticed again; the token an Aura's copy becomes is "created"; nothing is added to the roll.</summary>
    internal static Ablation TestAblation { get; set; }
    internal static bool Off(Ablation a) => (TestAblation & a) != 0;
}

public sealed partial class GameEngine
{
    // map: effect copySpell
    /// <summary>One word "target" of a spell or ability on the stack: what it has now, what may be chosen for a player, whether one may be chosen (null: yes), the chosen mode it is of,
    /// and what the whole set must also obey.</summary>
    private sealed record StackPart(ImmutableArray<Target> Present, Func<ImmutableArray<TargetOption>> Options, Func<Target, string?> WhyNot, int? Mode = null, Func<ImmutableArray<Target>, string?>? Whole = null);

    // ------------------------------------------------------------------ a spell or ability as a target (115.1, 115.5)
    private bool StackWordFits(string word, StackItem item, int by) => word switch
    {
        StackCopies.YourTriggered => item.Kind == StackItemKind.TriggeredAbility && item.ControllerIndex == by, // 113.8: whoever controls its source
        StackCopies.WithTargets => !item.Targets.IsDefaultOrEmpty,
        _ => true,
    };
    private ImmutableArray<TargetOption> StackWordOptions(string word, int by)
        => State.Stack.Where(i => StackWordFits(word, i, by)).Select(i => new TargetOption(TargetType.StackItem, i.StackId,
            $"{(i.Kind == StackItemKind.Spell ? "" : "ability of ")}{(Cards.TryGet(i.DefinitionId, out var d) && d != null ? d.Name : i.DefinitionId)} (stack #{i.StackId})")).ToImmutableArray();
    private string? WhyNotStackWord(string word, Target t, int by)
        => t.Type != TargetType.StackItem ? $"This targets a spell or ability on the stack (got {t.Type})."
            : State.Stack.FirstOrDefault(i => i.StackId == t.Id) is not { } item ? $"Stack #{t.Id} is no longer on the stack."
            : StackWordFits(word, item, by) ? null : $"Stack #{t.Id} is not {(word == StackCopies.YourTriggered ? "a triggered ability you control" : "a spell or ability with a target")}.";

    // ------------------------------------------------------------------ what its targets are
    /// <summary>The words "target" of a spell or ability on the stack, each judged for <paramref name="judge"/> (its controller, or its copy's) and for its own source.</summary>
    private ImmutableArray<StackPart> PartsOnStack(StackItem item, int judge)
    {
        if (!Cards.TryGet(item.DefinitionId, out var def) || def == null || item.Targets.IsDefaultOrEmpty) return ImmutableArray<StackPart>.Empty;
        string? Itself(Target t) => t.Type == TargetType.StackItem && t.Id == item.StackId ? "A spell or ability can't target itself (115.5)." : null;
        StackPart Read(CardDefinition view, ImmutableArray<Target> present, int? mode) => new(present, () => LegalTargetOptions(view, judge).Where(o => Itself(new Target(o.Type, o.Id)) == null).ToImmutableArray(),
            t => Itself(t) ?? ValidateTarget(view, t, judge), mode);
        if (item.Kind == StackItemKind.Spell)
            return PartsOf(def, item.Targets, item.Choices).Select((p, i) => Read(p.View, p.Targets, item.Choices?.Modes is { } ms ? ms[i] : null)).ToImmutableArray();
        if (item.Kind == StackItemKind.ActivatedAbility)
            return AbilityOfItem(item, def) is { } ab ? ImmutableArray.Create(Read(AbilityAsSpell(def, ab, item.SourceObjectId), item.Targets, null)) : ImmutableArray<StackPart>.Empty;
        if (item.TargetSpec == null) return ImmutableArray<StackPart>.Empty;
        StackPart Chosen(string spec, ImmutableArray<Target> present, Func<Target, bool>? seat = null, Func<ImmutableArray<Target>, string?>? whole = null)
            => new(present, () => TriggerTargetOptions(spec, judge, item.SourceObjectId).Where(o => seat == null || seat(new Target(o.Type, o.Id))).ToImmutableArray(),
                t => TriggerTargetLegal(ParseTargetSpec(BoundSpec(spec, item.SourceObjectId)), t, judge, item.SourceObjectId) && (seat == null || seat(t)) ? null : $"Target {t.Type} {t.Id} is not a legal target of this ability.", null, whole);
        if (item.Pump?.Word == DefendingPlayerWord)
        {
            int seat = item.Pump.TargetPlayers is { IsEmpty: false } dp ? dp[0] : -1;
            return ImmutableArray.Create(Chosen(item.TargetSpec, item.Targets, t => TargetSeat(t) == seat));
        }
        if (item.Pump?.Word == PerOpponentWord) // "for each opponent, up to one target creature that player controls": never two of one player's
            return ImmutableArray.Create(Chosen(item.TargetSpec, item.Targets, t => TargetSeat(t) is >= 0 and var s && s != judge,
                all => { var seats = SeatsOf(item, all); return seats.Distinct().Count() == seats.Length ? null : "Only one target for each opponent."; }));
        if (item.Pump?.GroupTargetSpec is { } group) // two words "target": the group first, then the one (0.3.42, §10)
            return ImmutableArray.Create(Chosen(group, item.Targets.RemoveAt(item.Targets.Length - 1)), Chosen(item.TargetSpec, ImmutableArray.Create(item.Targets[^1])));
        return ImmutableArray.Create(Chosen(item.TargetSpec, item.Targets));
    }

    /// <summary>The player each target was chosen for: as before where the target stays, else its controller now.</summary>
    private ImmutableArray<int> SeatsOf(StackItem item, ImmutableArray<Target> targets)
    {
        var old = item.Pump?.TargetPlayers ?? ImmutableArray<int>.Empty;
        return targets.Select((t, i) => i < old.Length && i < item.Targets.Length && item.Targets[i] == t ? old[i] : TargetSeat(t)).ToImmutableArray();
    }

    // ------------------------------------------------------------------ the effects (608.2c)
    private bool RunCopyOnStack(AbilityRun run, ReplacementTail next) => StartNewTargets(run, StackCopies.Ask.Copy, next);
    private bool RunChooseNewTargets(AbilityRun run, ReplacementTail next) => StartNewTargets(run, StackCopies.Ask.Change, next);

    /// <summary>707.10c, 115.7d: the questions first, one for each word "target"; nothing is logged before the last answer (I15). It left the stack meanwhile: nothing happens.</summary>
    private bool StartNewTargets(AbilityRun run, StackCopies.Ask kind, ReplacementTail next)
    {
        if (run.Target is not { Type: TargetType.StackItem } t || State.Stack.FirstOrDefault(i => i.StackId == t.Id) is not { } item || !State.Players[run.Controller].IsAlive) return RunTail(next, null);
        var st = new PendingCopyChoice(0, run.Controller, run.StackId, run.SourceId, item.StackId, item.DefinitionId, next) { Kind = kind };
        return !AskNewTargets(st, item) && CommitNewTargets(st, item);
    }

    /// <summary>115.7d, 115.7e: an original's new targets are judged for its own controller, a copy's for the copy's.</summary>
    private int JudgeOf(PendingCopyChoice st, StackItem item)
        => st.Kind == StackCopies.Ask.Change && !StackCopies.Off(StackCopies.Ablation.JudgedForChooser) ? item.ControllerIndex : st.PlayerIndex;

    /// <summary>Ask for the next word "target" that something else could be chosen for. False: nothing is left to ask.</summary>
    private bool AskNewTargets(PendingCopyChoice st, StackItem item)
    {
        var parts = PartsOnStack(item, JudgeOf(st, item));
        var by = st.ByMode ?? parts.Select(p => p.Present).ToImmutableArray();
        for (int i = st.Part; i < parts.Length; i++)
        {
            var p = parts[i];
            if (p.Present.IsEmpty) continue; // 115.7d: the number of targets never changes
            var options = p.Options();
            if (!options.Any(o => !p.Present.Contains(new Target(o.Type, o.Id))) && options.Length < 2) continue;
            int id = NextReq();
            _pendingCopyChoice = st with { RequestId = id, Part = i, ByMode = by, Count = p.Present.Length };
            Pending = new ChooseCopyTargetsRequest(id, st.PlayerIndex, item.StackId, item.DefinitionId, options)
            { Mode = p.Mode, Count = p.Present.Length, Current = p.Present, Original = st.Kind == StackCopies.Ask.Change };
            return true;
        }
        return false;
    }

    /// <summary>115.7d, 115.7f: a target that stays may be illegal; each new one must be legal, and only the final set counts. An empty answer keeps them all.</summary>
    private SubmitResult SubmitNewTargets(PendingCopyChoice st, ChooseCopyTargetsResponse resp)
    {
        if (State.Stack.FirstOrDefault(i => i.StackId == st.CopiedStackId) is not { } item) return SubmitResult.Fail($"Stack #{st.CopiedStackId} is no longer on the stack.");
        var parts = PartsOnStack(item, JudgeOf(st, item));
        if (st.ByMode is not { } by || st.Part >= parts.Length || by.Length != parts.Length) return SubmitResult.Fail("This spell or ability has no such targets.");
        var part = parts[st.Part];
        if (!resp.Targets.IsEmpty)
        {
            if (resp.Targets.Length != part.Present.Length) return SubmitResult.Fail($"This needs exactly {part.Present.Length} target(s): their number doesn't change (115.7d).");
            if (resp.Targets.Distinct().Count() != resp.Targets.Length) return SubmitResult.Fail("The same target can't be chosen twice (115.3).");
            for (int i = 0; i < resp.Targets.Length; i++)
                if (resp.Targets[i] != part.Present[i] && part.WhyNot(resp.Targets[i]) is string why) return SubmitResult.Fail(why);
            if (part.Whole?.Invoke(resp.Targets) is string all) return SubmitResult.Fail(all);
            by = by.SetItem(st.Part, resp.Targets);
        }
        Pending = null;
        var next = st with { ByMode = by, Part = st.Part + 1 };
        if (AskNewTargets(next, item)) return SubmitResult.Success();
        CommitNewTargets(next, item);
        if (Paused()) return SubmitResult.Success();
        AutoAdvance();
        return SubmitResult.Success();
    }

    /// <summary>The one event of the instruction, then the rest of the resolution, once.</summary>
    private bool CommitNewTargets(PendingCopyChoice st, StackItem item)
    {
        _pendingCopyChoice = null;
        var by = st.ByMode is { IsEmpty: false } b ? b : (ImmutableArray<ImmutableArray<Target>>?)null;
        var targets = by is { } chosen ? CastChoices.Flat(chosen) : item.Targets;
        var byMode = item.Choices?.ModeTargets == null ? null : by;
        ImmutableArray<int>? seats = IsPerPlayerTarget(item.Pump) && item.Pump!.TargetPlayers != null ? SeatsOf(item, targets) : null;
        if (st.Kind == StackCopies.Ask.Change)
        {
            if (!targets.SequenceEqual(item.Targets)) Append(new TargetsChangedEvent(0, item.StackId, st.PlayerIndex, targets) { ByMode = byMode, Seats = seats });
        }
        else if (item.Kind == StackItemKind.Spell) AppendSpellCopy(st.PlayerIndex, item, targets, byMode);
        else // 707.10, 707.10b: the same ability, from the same source, under the copy's controller; never activated or triggered, so nothing makes it "trigger an additional time" (603.2d)
            for (int more = StackCopies.Off(StackCopies.Ablation.CountsAsTrigger) ? EffectHooks.ExtraTriggers(item.SourceObjectId, State, Cards) : 0; more >= 0; more--)
                Append(new AbilityCopiedEvent(0, WithTargetsOf(item, targets, byMode, seats) with { StackId = State.NextStackId, Chapter = 0, ControllerIndex = StackCopies.Off(StackCopies.Ablation.KeepsController) ? item.ControllerIndex : st.PlayerIndex }, item.StackId));
        return RunTail(st.Tail, null);
    }

    internal static StackItem WithTargetsOf(StackItem item, ImmutableArray<Target> targets, ImmutableArray<ImmutableArray<Target>>? byMode, ImmutableArray<int>? seats) => item with
    {
        Targets = targets,
        Choices = byMode != null && item.Choices != null ? item.Choices with { ModeTargets = byMode } : item.Choices,
        Pump = seats != null && item.Pump != null ? item.Pump with { TargetPlayers = seats } : item.Pump,
    };

    /// <summary>707.10, 707.10a: a copy of a spell: owned and controlled by whoever makes it, flagged so that it ceases to exist off the stack (or becomes a token: a permanent spell, 608.3f).</summary>
    private void AppendSpellCopy(int by, StackItem of, ImmutableArray<Target> targets, ImmutableArray<ImmutableArray<Target>>? byMode)
        => Append(new SpellCopiedEvent(0, new GameObject(State.NextObjectId, of.DefinitionId, by, by, Zone.Stack, false, 0, 0, State.TurnNumber, false, true)
        { AsAdventure = State.Objects.TryGetValue(of.SourceObjectId, out var o) && o.AsAdventure }, State.NextStackId, by, targets, of.StackId) { Choices = CopiedChoices(of, byMode) }); // F: 716.3c

    /// <summary>A player left while this was asked: the same question where nothing about it changed, else asked anew from this word on, or done if nothing is left to choose.
    /// Returns true when the rest of the resolution ran.</summary>
    private bool ReaskNewTargets(PendingCopyChoice st, StackItem item, ChooseCopyTargetsRequest? asked)
    {
        if (!AskNewTargets(st, item)) { CommitNewTargets(st, item); return true; }
        if (asked != null && Pending is ChooseCopyTargetsRequest now && now.Options.SequenceEqual(asked.Options) && _pendingCopyChoice!.Part == st.Part) { Pending = asked; _pendingCopyChoice = st; }
        return false;
    }

    // ------------------------------------------------------------------ a number added to a roll (706.2)
    /// <summary>"Roll a d20 and add ...": read as the die is rolled, and never raised to 0 (a negative power is subtracted, 107.1b).</summary>
    private int? AddedToRoll(AbilityRun run, AbilityEffect e)
        => e.RollPlus is not { } plus ? null : Amounts.Unfloored(plus, new AmountContext(run.Controller, run.SourceId, null, null, LastKnownFromLog, run.X), State, Cards);
}
