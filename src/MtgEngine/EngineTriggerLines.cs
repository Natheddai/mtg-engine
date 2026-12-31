using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>PlayerApi 1.37.0 (D121): a triggered ability as a player reads it, wherever one is named: on the stack, in its target prompt, in its "you may" question and when it is
/// dropped. What set it off comes first (603.2), then the card's own sentence. TriggerName stays the log's internal name and is shown to nobody. Everything is read from the log
/// (I7: a trigger's creation is logged), so state and events are what they were.</summary>
public sealed partial class GameEngine
{
    /// <summary>TEST-ONLY ablation (TriggerLineTests): a stack line is the internal name, as before 1.37.0.</summary>
    internal static bool TestInternalTriggerNames { get; set; }

    /// <summary>"Grizzly Bears died. Whenever another artifact or creature is put into a graveyard from the battlefield, ..."; the sentence alone where nothing is known to have set it off.</summary>
    internal string TriggerLine(int seat, QueuedTrigger q)
    {
        var item = TriggerItem(seat, q);
        return item.Cause is { } cause ? $"{cause}. {item.Text}" : item.Text;
    }

    /// <summary>The trigger with its card's name in front, for a question or a reason that stands alone.</summary>
    private string NamedTriggerLine(int seat, QueuedTrigger q) => $"{TriggerItem(seat, q).SourceName}: {TriggerLine(seat, q)}";

    /// <summary>The same for a resolving item; its card's name when its trigger isn't in the log.</summary>
    private string NamedTriggerLine(int seat, StackItem it, CardDefinition def) => QueuedBehind(new[] { it }).TryGetValue(it.StackId, out var q) ? NamedTriggerLine(seat, q) : def.Name;

    /// <summary>The queued trigger behind each triggered ability of <paramref name="items"/>, by stack id: a copy's is the one of the ability it copies (707.10). One pass back through
    /// the log, which ends as soon as every one is found.</summary>
    private Dictionary<int, QueuedTrigger> QueuedBehind(IEnumerable<StackItem> items)
    {
        var found = new Dictionary<int, QueuedTrigger>();
        var byStack = items.Where(i => i.Kind == StackItemKind.TriggeredAbility).ToDictionary(i => i.StackId, i => new List<int> { i.StackId });
        var byTrigger = new Dictionary<int, List<int>>();
        for (int k = _log.Count - 1; k >= 0 && byStack.Count + byTrigger.Count > 0; k--)
            switch (_log[k])
            {
                case TriggerPlacedEvent p when byStack.Remove(p.StackId, out var ids): byTrigger[p.TriggerId] = ids; break;
                case AbilityCopiedEvent c when byStack.Remove(c.Item.StackId, out var ids):
                    if (byStack.TryGetValue(c.SourceStackId, out var more)) more.AddRange(ids); else byStack[c.SourceStackId] = ids;
                    break;
                case TriggerQueuedEvent q when byTrigger.Remove(q.Trigger.TriggerId, out var ids): foreach (int id in ids) found[id] = q.Trigger; break;
            }
        return found;
    }

    /// <summary>What seat <paramref name="seat"/> reads for each item of the stack: PlayerApi's StackItemView.Description.</summary>
    internal Dictionary<int, string?> StackLines(int seat)
    {
        if (State.Stack.IsEmpty) return new Dictionary<int, string?>();
        var triggers = TestInternalTriggerNames ? new Dictionary<int, QueuedTrigger>() : QueuedBehind(State.Stack);
        return State.Stack.ToDictionary(it => it.StackId, it => triggers.TryGetValue(it.StackId, out var q) ? TriggerLine(seat, q) : StackDescription(it));
    }
}
