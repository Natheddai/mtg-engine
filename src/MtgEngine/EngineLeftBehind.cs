using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MtgEngine;

/// <summary>D111 (800.4a, 800.4c): what a player who left still controlled, though it isn't theirs, is exiled.</summary>
public sealed partial class GameEngine
{
    private const string LeftBehindReason = "800.4a: its controller left the game";
    /// <summary>TEST-ONLY ablation: it stays (as before 0.3.77). Never set by engine code.</summary>
    internal static bool TestLeftBehindStays { get; set; }

    /// <summary>800.4a, last step, straight after the player went: cards on the stack they controlled (the fold took the stack item, the card is another player's),
    /// then the permanents. A permanent waits for the main loop's next pass while a simultaneous event is open, or where its move could ask something during a staged choice.</summary>
    private void ExileLeftBehind()
    {
        if (TestLeftBehindStays) return;
        foreach (int id in State.Objects.Values.Where(o => o.Zone == Zone.Stack && !o.IsCopy && !State.Stack.Any(it => it.Kind == StackItemKind.Spell && it.SourceObjectId == o.Id)).Select(o => o.Id).OrderBy(x => x).ToArray())
            MoveZone(id, Zone.Exile, null, LeftBehindReason);
        if (_group == null && !State.ReplacementEffects.Any(r => r.ReplacesEvent == "zoneChange")) ExileUncontrolled();
    }

    /// <summary>800.4a and 800.4c: every permanent whose derived controller (I23) is a player who left: one simultaneous exile. Asked at every pass of the main loop, so only
    /// once somebody has left. A permanent somebody else controls through an effect stays until that effect ends.</summary>
    private bool ExileUncontrolled()
    {
        if (State.Losers.IsEmpty || TestLeftBehindStays) return false;
        List<int>? ids = null;
        foreach (int id in State.Battlefield) if (!State.Players[Ctl(State.Objects[id])].IsAlive) (ids ??= new()).Add(id);
        if (ids == null) return false;
        if (ids.Count > 1) OpenGroup(ExileGroupKind, State, ids.ToImmutableHashSet());
        ContinueMoves(ids.Select(id => new MoveIntent(id, Zone.Exile, null, LeftBehindReason, null, false, false, null)).ToImmutableArray(), ids.Count > 1 ? new CloseGroupTail(ExileGroupKind, NoTail.Instance) : NoTail.Instance);
        return true;
    }
}
