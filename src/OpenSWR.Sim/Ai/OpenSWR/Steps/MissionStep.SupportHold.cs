using static OpenSWR.Sim.Ai.OpenSWRController;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// The support hold (Alliance): an own populated system below the control share is held only by its troops, so a
/// landing that beats them takes it. Diplomacy there lifts it to the control share, where it stays own without troops.
/// </summary>
internal sealed partial class MissionStep
{
    /// <summary>The target of the Send call in progress when it is a fragile own system.</summary>
    StarSystem? _fragileTarget;

    /// <summary>
    /// The fragile systems a support hold diplomacy went to, until they reach the control share or are lost
    /// (measurement only, kept while a recorder is attached; not saved).
    /// </summary>
    readonly List<StarSystem> _supportHeld = [];

    /// <summary>
    /// The fragile own systems: populated, the side's share below the control share, own usable troops there and no
    /// known enemy fleet there. Most known enemy fleets within reach first, then the highest value.
    /// </summary>
    List<StarSystem> FragileSystems(
        GameState game, Known known, Dictionary<StarSystem, Seen> views, Func<StarSystem, int> share)
    {
        var fleetsAt = game.Systems
            .Select(s => (System: s, Count: known.Fleets(s, ai.Enemy).Count))
            .Where(x => x.Count > 0)
            .ToList();
        int InReach(StarSystem system) =>
            fleetsAt.Where(x => Orders.TravelDays(game, x.System, system, ReachSpeed) <= ReachDays).Sum(x => x.Count);
        return [.. game.Systems
            .Where(s => views[s].Owner == ai.Side
                && views[s].Populated
                && !views[s].Destroyed
                && share(s) < game.Rules.SupportControlShare
                && s.Contents.Any(t => AiQueries.OwnTroop(t, ai.Side) && t.Usable)
                && fleetsAt.All(x => x.System != s))
            .OrderByDescending(InReach)
            .ThenByDescending(s => ai.SystemValues.Values.GetValueOrDefault(s.Ref))
            .ThenBy(s => s.Key)];
    }

    /// <summary>Counts a support hold diplomacy and keeps its system for the lifted count (measurement only).</summary>
    void CountSupportHoldSent(StarSystem target)
    {
        if (ai.Recorder is not { } recorder)
        {
            return;
        }

        recorder.SupportHoldSent++;
        if (!_supportHeld.Contains(target))
        {
            _supportHeld.Add(target);
        }
    }

    /// <summary>
    /// Counts the held systems that reached the control share while still own, and forgets those and the lost ones
    /// (measurement only).
    /// </summary>
    void CountSupportHoldLifted(GameState game)
    {
        if (ai.Recorder is not { } recorder)
        {
            return;
        }

        foreach (StarSystem system in _supportHeld
            .Where(s => s.Owner != ai.Side || s.SupportFor(ai.Side) >= game.Rules.SupportControlShare).ToList())
        {
            if (system.Owner == ai.Side)
            {
                recorder.SupportHoldLifted++;
            }

            _supportHeld.Remove(system);
        }
    }
}
