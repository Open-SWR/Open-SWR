namespace OpenSWR.Sim.Ai;

/// <summary>
/// TroopFeed (Empire side): a swarm group whose fleet has the troop room for its target but whose base has no spare troops gets
/// spare troops sent to its staging system from the nearest own bases (only what the bases can spare), instead of waiting.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>TroopFeed: the most troops sent per decision and the days before a staging system is fed again.</summary>
    public const int FeedMoves = 4, FeedWaitDays = 10;

    /// <summary>TroopFeed: the last day each staging system was fed (not saved: a loaded game may feed once early).</summary>
    readonly SortedDictionary<uint, int> _fedOn = [];

    void FeedGroups(GameState game, Known k, HashSet<GameObject> used, IReadOnlyList<Fleet> fleets)
    {
        if (!On(V7.TroopFeed)) return;
        int moves = 0;
        foreach (var g in _groups.Where(g => g.Target is not null && g.Target != _siege))
        {
            if (fleets.FirstOrDefault(x => x.Ref == g.Fleet) is not { Enroute: false } host || host.Container != g.Staging || g.Staging is not { } staging) continue;
            if (!FitsRoom(game, k, host, g.Target) || SwarmSpare(game, staging, used).Count > 0) continue;
            if (_fedOn.TryGetValue(staging.Ref, out int last) && game.Day - last < FeedWaitDays) continue;
            int lack = SwarmTroopsFor(game, k, host, g.Target) - TroopsAboard([host]);
            if (lack <= 0) continue;
            var stagings = _groups.Select(o => o.Staging).ToHashSet();
            foreach (var from in Own(game).Where(x => x != staging && !stagings.Contains(x) && !AtRisk(x)).OrderBy(x => Orders.Distance(x, staging)).ThenBy(x => x.Key).ToList())
            {
                foreach (var troop in SwarmSpare(game, from, used))
                {
                    if (lack <= 0 || moves >= FeedMoves || !Room) break;
                    if (!Issue(game, Move(Side, troop, staging), used)) continue;
                    lack--;
                    moves++;
                    _fedOn[staging.Ref] = game.Day;
                }
                if (lack <= 0 || moves >= FeedMoves || !Room) break;
            }
        }
    }
}
