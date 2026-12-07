namespace OpenSWR.Sim.Ai;

/// <summary>
/// The line fleet's massing (Alliance): once the main groups are formed, the other idle fleets join them instead of
/// attacking alone.
/// </summary>
internal sealed partial class SwarmStep
{
    /// <summary>
    /// Each idle own fleet at an own system that leads no group joins the nearest group fleet waiting at its staging
    /// system: in the same system it hands over its ships, fighters and troops; elsewhere, once idle past
    /// <see cref="IdleDays"/>, it moves to that staging system.
    /// </summary>
    internal void GatherMainFleets(GameState game, Claims used, List<Fleet> fleets)
    {
        var hosts = _groups
            .Select(g => fleets.FirstOrDefault(f => f.Ref == g.Fleet) is { Enroute: false } host
                && host.Container == g.Staging
                && !used.Contains(host) ? host : null)
            .OfType<Fleet>()
            .ToList();
        if (hosts.Count == 0)
        {
            return;
        }

        foreach (Fleet fleet in fleets
            .Where(f => _groups.All(g => g.Fleet != f.Ref)
                && ai.Queries.Idle(game, f, used)
                && f.Container is StarSystem { } at
                && at.Owner == ai.Side)
            .OrderBy(f => f.Key)
            .ToList())
        {
            if (!ai.Desk.Room)
            {
                return;
            }

            var at = (StarSystem)fleet.Container!;
            Fleet host = hosts.OrderBy(h => Orders.Distance(at, (StarSystem)h.Container!)).ThenBy(h => h.Key).First();
            if (host.Container == at)
            {
                var cargo = fleet.Contents.Where(x => x is not Character && x.Existing && !x.Enroute).ToList();
                if (cargo.Count > 0)
                {
                    ai.Desk.Issue(game, new Command(CommandType.Move, ai.Side)
                    {
                        Targets = [.. cargo.Select(x => (x, GroupMode.Object))],
                        ArgRef = host,
                    }, used);
                }
            }
            else if (_idleSince.TryGetValue(fleet.Ref, out int since) && game.Day - since > IdleDays)
            {
                ai.Desk.Issue(game, OrderDesk.Move(ai.Side, fleet, host.Container!), used);
            }
        }
    }
}
