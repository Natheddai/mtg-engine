using System.Collections.Immutable;
using System.Linq;
// E10 (0.3.59, D93): what untaps in a player's untap step (502.3) and what an exerted permanent does then (701.43a).

namespace MtgEngine;

public sealed partial class GameEngine
{
    // map: cost exert
    /// <summary>502.3: the permanents this player controls untap at once, except the ones this player exerted (701.43a: "it won't untap
    /// during your next untap step"; exerted twice, both effects end with this step, 701.43b; under another player's control it untaps in
    /// theirs). Who controls a permanent is its derived controller (I23). The event names the permanents only when they aren't simply
    /// every tapped one stored under this player, so older logs stay as they are.</summary>
    private UntapAllEvent UntapStepNow(int player)
    {
        bool stored = (TestE10Ablation & E10Ablation.UntapStoredController) != 0, everyone = (TestE10Ablation & E10Ablation.ExertEveryPlayer) != 0;
        var tapped = State.Battlefield.Where(id => State.Objects.TryGetValue(id, out var o) && o.Tapped).Select(id => State.Objects[id]).ToList();
        var mine = tapped.Where(o => (stored ? EffectHooks.StoredForAblation(o) : Ctl(o)) == player).ToList();
        var stay = (TestE10Ablation & E10Ablation.ExertIgnored) != 0 ? ImmutableArray<int>.Empty
            : mine.Where(o => everyone ? o.ExertedBy != 0 : (o.ExertedBy & 1 << player) != 0).Select(o => o.Id).ToImmutableArray();
        var untap = mine.Select(o => o.Id).Except(stay).ToImmutableArray();
        bool plain = stay.IsEmpty && untap.SequenceEqual(tapped.Where(o => EffectHooks.StoredForAblation(o) == player).Select(o => o.Id));
        return plain ? new UntapAllEvent(0, player) : new UntapAllEvent(0, player, untap, stay.IsEmpty ? null : stay);
    }
}
