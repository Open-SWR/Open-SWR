namespace OpenSWR.Sim.Ai;

/// <summary>
/// With the enemy down to its last systems, swarm targets within the fleet's troop room and reloads where spare troops are.
/// Views and own data only; no draws.
/// </summary>
public sealed partial class OpenSWRController
{
    /// <summary>The most enemy systems the view shows for the troop-room rules to act.</summary>
    public const int LastReloadSystems = 2;

    // this decision's test (the view shows the enemy owning at most LastReloadSystems systems). Groups at the last
    // enemy systems otherwise wait for ever at a base with no spare troops, short of the troops a landing needs
    bool _lastReload;
    /// <summary>The target's attack troops fit the fleet's troop room.</summary>
    internal bool FitsRoom(GameState game, Known k, Fleet f, StarSystem target) => AttackTroopsFor(k, target) <= FleetRoom(game, f);

    /// <summary>
    /// For a group short of troops with no spare at its base, the nearest own system whose spare troops cover
    /// what it lacks (null: none, keep today's behaviour). Lack = the group's troops - the troops aboard its fleet.
    /// </summary>
    internal StarSystem? ReloadBase(GameState game, Known k, AttackGroup g, Fleet f, HashSet<GameObject> used)
    {
        if (g.Staging is not { } s || SwarmSpare(game, s, used).Count > 0) return null;
        int lack = SwarmTroopsFor(game, k, f, g.Target) - TroopsAboard([f]);
        if (lack <= 0) return null;
        return Own(game).Where(x => x != s && SwarmSpare(game, x, used).Count >= lack).OrderBy(x => Orders.Distance(s, x)).ThenBy(x => x.Key).FirstOrDefault();
    }
}
