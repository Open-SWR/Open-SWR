using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The last scout (Alliance): in the last-systems endgame the view can miss some of the last Empire systems, and the
/// sweep can only attack what the view shows. Scouting looks again sooner, idle scouting units take
/// explored systems too, and the likely Empire systems go first.
/// </summary>
internal sealed partial class MissionStep
{
    /// <summary>
    /// The scouting targets: systems not own, not destroyed, not live and not seen for ScoutAgainDays (the last scout:
    /// FreshDays); home sector first, then by ring, nearest system first (the last scout:
    /// <see cref="LastScoutOrder"/>).
    /// </summary>
    List<StarSystem> Unscouted(
        GameState game,
        Dictionary<StarSystem, Seen> views,
        SectorMap map,
        StarSystem? origin,
        bool lastScout)
    {
        int scoutAgain = lastScout ? FreshDays : ScoutAgainDays;
        IEnumerable<StarSystem> stale = game.Systems.Where(s => views[s].Owner != ai.Side
            && !views[s].Destroyed
            && !Knowledge.IsLive(s, ai.Side)
            && (!ai.Memory.Seen.TryGetValue(s.Ref, out int day) || game.Day - day >= scoutAgain));
        return lastScout
            ? LastScoutOrder(game, views, map, origin, stale)
            : [.. stale
                .OrderBy(s => map.RingOf(s))
                .ThenBy(s => origin is null ? 0 : Orders.Distance(origin, s))
                .ThenBy(s => s.Key)];
    }

    /// <summary>
    /// The last scout's scouting order: systems the view last saw Empire-held first, then the nearest to a system the
    /// view shows Empire-held, then by ring, nearest to the home sector, key.
    /// </summary>
    internal List<StarSystem> LastScoutOrder(
        GameState game,
        Dictionary<StarSystem, Seen> views,
        SectorMap map,
        StarSystem? origin,
        IEnumerable<StarSystem> stale)
    {
        var enemyHeld = game.Systems.Where(s => views[s].Owner == ai.Enemy && !views[s].Destroyed).ToList();
        int NearestEnemy(StarSystem system) =>
            enemyHeld.Count == 0 ? 0 : enemyHeld.Min(e => Orders.Distance(e, system));
        return [.. stale
            .OrderBy(s => views[s].Owner == ai.Enemy ? 0 : 1)
            .ThenBy(NearestEnemy)
            .ThenBy(s => map.RingOf(s))
            .ThenBy(s => origin is null ? 0 : Orders.Distance(origin, s))
            .ThenBy(s => s.Key)];
    }

    /// <summary>
    /// Measurement only: a reconnaissance sent in the last-systems endgame, and whether the Empire owned the system
    /// while the view did not show it.
    /// </summary>
    void CountLastScout(StarSystem system, Seen view, bool lastSystems)
    {
        if (!lastSystems || ai.Recorder is not { } recorder)
        {
            return;
        }

        recorder.LastScoutRecon++;
        if (system.Owner == ai.Enemy && view.Owner != ai.Enemy)
        {
            recorder.LastScoutHidden++;
        }
    }
}
