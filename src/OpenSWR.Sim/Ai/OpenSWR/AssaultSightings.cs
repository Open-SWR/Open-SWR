using Known = OpenSWR.Sim.Ai.OpenSWRController.Known;

namespace OpenSWR.Sim.Ai;

/// <summary>
/// Measurement: for own systems lost to troop assault, how the side saw the attack coming. Recorded only when aimatch
/// asks; no effect on play. Views and own data only; no draws.
/// </summary>
internal sealed class AssaultSightings(OpenSWRController ai)
{
    /// <summary>
    /// A threat: the own system, the known enemy fleets with troops Enroute to or in orbit there, their known strength
    /// and troops, the expected landing in days.
    /// </summary>
    internal sealed record AssaultThreat(
        StarSystem System, List<GameObject> Fleets, int Strength, int Troops, int LandingDays);

    /// <summary>
    /// Measurement: per own system, the first decision day a threat was known, its strength and troops, and the own
    /// fleets then (travel days, strength).
    /// </summary>
    readonly Dictionary<uint, (int First, int Strength, int Troops, List<(int Days, int Strength)> Fleets)>
        _threatSeen = [];

    /// <summary>
    /// The threats: per own system, the known enemy fleets carrying troops Enroute there or in orbit (Inferred: troop
    /// capacity of
    /// their known capital ships, as the watch reads it, or known troops aboard). Landing: in orbit 1 day (Inferred: a
    /// landing is not instant); Enroute the watch's estimate (travel days, speed 100, from the nearest system seen as
    /// the enemy's; at least 1).
    /// </summary>
    internal List<AssaultThreat> Threats(GameState game, Known known)
    {
        var result = new List<AssaultThreat>();
        var enemies = game.Systems
            .Where(s => Knowledge.See(game, s, ai.Side) is { Owner: var o, Destroyed: false } && o == ai.Enemy)
            .ToList();
        int Capacity(GameObject fleet) => known.Contents(fleet)
            .Where(v => Family.IsCapitalShip(v.Object.Type))
            .Sum(v => (int)(game.Definitions.CapitalShips
                .FirstOrDefault(r => r.Common.Ref == v.Object.Type)?.TroopCapacity ?? 0))
            + known.Contents(fleet)
                .SelectMany(v => known.Contents(v.Object))
                .Count(v => v.In(Families.Troop, Families.CapitalShip));
        foreach (StarSystem system in ai.Queries.Own(game))
        {
            var views = known.Contents(system)
                .Where(v => v.Object is Fleet && v.Owner == ai.Enemy && Capacity(v.Object) > 0)
                .ToList();
            if (views.Count == 0)
            {
                continue;
            }

            bool orbit = views.Any(v => !v.Enroute);
            int landing = orbit
                ? 1
                : Math.Max(1, enemies
                    .Select(e => Orders.TravelDays(game, e, system, OpenSWRController.ReachSpeed))
                    .DefaultIfEmpty(1)
                    .Min());
            var fleets = views.Select(v => v.Object).ToList();
            result.Add(new(system, fleets, fleets.Sum(f => known.Strength(f, ai.Enemy)), fleets.Sum(Capacity),
                landing));
        }
        return result;
    }

    /// <summary>
    /// Measurement each decision (aimatch only): the first sighting of a threat per own system, kept while it lasts.
    /// </summary>
    internal void WatchThreats(GameState game, Known known)
    {
        if (ai.Recorder?.AssaultLossesSeen is null)
        {
            return;
        }

        List<AssaultThreat> threats = Threats(game, known);
        foreach (uint systemRef in _threatSeen.Keys
                     .Where(r => threats.All(t => t.System.Ref != r)
                         && game.Systems.First(s => s.Ref == r).Owner == ai.Side)
                     .ToList())
        {
            _threatSeen.Remove(systemRef);
        }

        foreach (AssaultThreat threat in threats)
        {
            var fleets = ai.Queries.Fleets(game)
                .Where(f => f.Container is StarSystem at && at != threat.System && f.Usable)
                .Select(f => (
                    Days: Orders.TravelDays(
                        game, (StarSystem)f.Container!, threat.System, Math.Max(1, Orders.Speed(game, f))),
                    Strength: known.Strength(f, ai.Side)))
                .ToList();
            if (_threatSeen.TryGetValue(
                threat.System.Ref,
                out (int First, int Strength, int Troops, List<(int Days, int Strength)> Fleets) seen))
            {
                _threatSeen[threat.System.Ref] = (
                    seen.First,
                    Math.Max(seen.Strength, threat.Strength),
                    Math.Max(seen.Troops, threat.Troops),
                    seen.Fleets);
            }
            else
            {
                _threatSeen[threat.System.Ref] = (game.Day, threat.Strength, threat.Troops, fleets);
            }
        }
    }

    /// <summary>
    /// Measurement at a loss to troop assault (Inferred: a loss where the side's view shows enemy troops):
    /// seen beforehand, warning days, attacker, and the nearest own fleet that could have arrived within the warning.
    /// </summary>
    internal void RecordAssaultSeen(GameState game, Known? known, StarSystem lost)
    {
        if (ai.Recorder?.AssaultLossesSeen is not { } lossesSeen
            || known is null
            || ai.Queries.EnemyTroops(known, lost) == 0)
        {
            return;
        }

        if (!_threatSeen.Remove(
            lost.Ref, out (int First, int Strength, int Troops, List<(int Days, int Strength)> Fleets) seen))
        {
            lossesSeen.Add(new(
                game.Day,
                lost.Ref,
                false,
                0,
                known.Strength(lost, ai.Enemy),
                ai.Queries.EnemyTroops(known, lost),
                0,
                0));
            return;
        }
        int warning = game.Day - seen.First;
        var inTime = seen.Fleets.Where(f => f.Days <= warning).OrderBy(f => f.Days).ToList();
        lossesSeen.Add(new(
            game.Day,
            lost.Ref,
            true,
            warning,
            seen.Strength,
            seen.Troops,
            inTime.Count > 0 ? inTime[0].Strength : -1,
            inTime.Count > 0 ? inTime[0].Days : -1));
    }
}
