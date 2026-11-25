namespace OpenSWR.Sim.Ai;

/// <summary>
/// OrbitPickets (Empire side): the Alliance AI never picks an assault target with an enemy fleet in orbit, and it lands on the
/// richest own system it can reach. So after the missions, fleets every other step left idle go to the most valuable threatened
/// own systems that have no own fleet in orbit, at most <see cref="MaxPickets"/> per decision. A fleet is never taken from a
/// threatened system it alone guards.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>OrbitPickets: the most picket moves per decision.</summary>
    public const int MaxPickets = 4;

    void OrbitPickets(GameState game, Known k, HashSet<GameObject> used)
    {
        var places = EnemyPlaces(game, k);
        var fleets = Fleets(game).ToList();
        var guarded = fleets.Select(f => f.Container).OfType<StarSystem>().ToHashSet();
        var targets = Own(game).Where(s => s.Populated && !guarded.Contains(s))
            .Select(s => (S: s, T: Threat(game, k, s, places))).Where(x => x.T > 0)
            .OrderByDescending(x => _values.GetValueOrDefault(x.S.Ref) * (1 + x.T)).ThenBy(x => x.S.Key).Take(MaxPickets).ToList();
        foreach (var (s, _) in targets)
        {
            if (!Room) return;
            var f = fleets.Where(f => Idle(game, f, used) && f.Container is StarSystem x && x.Owner == Side
                    && (fleets.Count(o => o.Container == x) > 1 || Threat(game, k, x, places) == 0))
                .OrderBy(f => Orders.TravelDays(game, (StarSystem)f.Container!, s, Orders.Speed(game, f))).ThenBy(f => f.Key).FirstOrDefault();
            if (f is not null) Issue(game, Move(Side, f, s), used);
        }
    }
}
